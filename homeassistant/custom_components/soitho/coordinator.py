"""Reads the shared tasks every minute and announces reminders and new tasks."""

from __future__ import annotations

from datetime import datetime, timedelta
import logging
from typing import Any

from homeassistant.config_entries import ConfigEntry
from homeassistant.core import CALLBACK_TYPE, HomeAssistant, callback
from homeassistant.exceptions import ConfigEntryAuthFailed
from homeassistant.helpers.event import async_track_point_in_utc_time
from homeassistant.helpers.storage import Store
from homeassistant.helpers.update_coordinator import DataUpdateCoordinator, UpdateFailed
from homeassistant.util import dt as dt_util

from .api import SoithoAuthError, SoithoClient, SoithoError
from .const import (
    DOMAIN,
    EVENT_ASSIGNED,
    EVENT_REMINDER,
    EVENT_SPEND_REQUEST,
    UPDATE_INTERVAL,
)

_LOGGER = logging.getLogger(__name__)

# The server lists reminders of the last hour, so that one that fell in a
# restart is still announced; remember what was sent for longer than that.
KEEP_SENT = timedelta(days=2)
MAX_KNOWN = 2000

type SoithoConfigEntry = ConfigEntry[SoithoCoordinator]


class SoithoCoordinator(DataUpdateCoordinator[dict[str, Any]]):
    """The list of tasks, shared by every entity."""

    config_entry: SoithoConfigEntry

    def __init__(
        self, hass: HomeAssistant, entry: SoithoConfigEntry, client: SoithoClient
    ) -> None:
        """Poll the server once a minute."""
        super().__init__(
            hass,
            _LOGGER,
            config_entry=entry,
            name=DOMAIN,
            update_interval=UPDATE_INTERVAL,
        )
        self.client = client
        self._store: Store[dict[str, Any]] = Store(
            hass, 1, f"{DOMAIN}.{entry.entry_id}", private=True
        )
        # Reminder keys already announced, with their time.
        self._sent: dict[str, str] = {}
        # Task id (as text, for the store) to the members it was announced to.
        self._known: dict[str, list[int]] = {}
        # Spend request ids already announced.
        self._spend: list[str] = []
        self._first_run = True
        self._cancel_timer: CALLBACK_TYPE | None = None

    async def _async_setup(self) -> None:
        if stored := await self._store.async_load():
            self._sent = stored["sent"]
            self._known = stored["known"]
            self._spend = stored.get("spend", [])
            self._first_run = False

    async def _async_update_data(self) -> dict[str, Any]:
        try:
            data = await self.client.get_tasks()
        except SoithoAuthError as err:
            raise ConfigEntryAuthFailed(str(err)) from err
        except SoithoError as err:
            raise UpdateFailed(str(err)) from err
        self._announce_assigned(data)
        self._announce_spend_requests(data)
        self._announce_reminders(data)
        self._first_run = False
        return data

    @callback
    def shutdown_timer(self) -> None:
        """Stop waiting for the next reminder."""
        if self._cancel_timer:
            self._cancel_timer()
            self._cancel_timer = None

    @callback
    def _save(self) -> None:
        self._store.async_delay_save(
            lambda: {"sent": self._sent, "known": self._known, "spend": self._spend}, 1
        )

    def _names(self, data: dict[str, Any], ids: list[int]) -> list[str]:
        names = {m["id"]: m["name"] for m in data["members"]}
        return [names[i] for i in ids if i in names]

    def _announce_assigned(self, data: dict[str, Any]) -> None:
        """Tell members about tasks they just got, never the one who made it."""
        everyone = [m["id"] for m in data["members"]]
        changed = False
        for item in data["items"]:
            if item["done"]:
                continue
            key = str(item["id"])
            assignee = item["assigneeId"]
            members = everyone if assignee == 0 else [assignee]
            before = self._known.get(key, [])
            if set(members) <= set(before):
                continue
            self._known[key] = sorted({*before, *members})
            changed = True
            new = [
                m for m in members if m not in before and m != item["createdById"]
            ]
            if new and not self._first_run:
                self.hass.bus.async_fire(
                    EVENT_ASSIGNED,
                    {
                        "uid": item["uid"],
                        "title": item["title"],
                        "created_by": item["createdBy"],
                        "due": item["dueAt"] or item["dueDate"],
                        "members": self._names(data, new),
                    },
                )
        if len(self._known) > MAX_KNOWN:
            open_ids = {str(i["id"]) for i in data["items"]}
            self._known = {k: v for k, v in self._known.items() if k in open_ids}
        if changed or self._first_run:
            self._save()

    def _announce_spend_requests(self, data: dict[str, Any]) -> None:
        """Tell the partner, once, about a request to spend shared money."""
        requests = data.get("spendRequests", [])
        new = [r for r in requests if r["id"] not in self._spend]
        if not new:
            return
        self._spend = [*self._spend, *(r["id"] for r in new)][-MAX_KNOWN:]
        self._save()
        if self._first_run:
            return
        for request in new:
            self.hass.bus.async_fire(
                EVENT_SPEND_REQUEST,
                {
                    "id": request["id"],
                    "requester": request["requester"],
                    "amount": request["amount"],
                    "purpose": request["purpose"],
                    "fund": request["fund"],
                    "members": self._names(data, request["waitingIds"]),
                },
            )

    @callback
    def _announce_reminders(
        self, data: dict[str, Any], now: datetime | None = None
    ) -> None:
        """Announce what is due and wait for the next one."""
        now = now or dt_util.utcnow()
        self.shutdown_timer()
        changed = False
        for reminder in data["reminders"]:
            if reminder["key"] in self._sent:
                continue
            at = dt_util.as_utc(datetime.fromisoformat(reminder["at"]))
            if at > now:
                # The list is in order, so this is the next one.
                @callback
                def due(moment: datetime) -> None:
                    self._announce_reminders(data, moment)

                self._cancel_timer = async_track_point_in_utc_time(self.hass, due, at)
                break
            self._sent[reminder["key"]] = at.isoformat()
            changed = True
            if self._first_run:
                # Just installed: the last hour was reminded some other way.
                continue
            self.hass.bus.async_fire(
                EVENT_REMINDER,
                {
                    "uid": reminder["uid"],
                    "title": reminder["title"],
                    "text": reminder["text"],
                    "members": self._names(data, reminder["memberIds"]),
                },
            )
        if changed:
            oldest = (now - KEEP_SENT).isoformat()
            self._sent = {k: v for k, v in self._sent.items() if v > oldest}
            self._save()
