"""Counts for the dashboard, the morning digest, and the next reminder."""

from __future__ import annotations

from datetime import datetime
from typing import Any

from homeassistant.components.sensor import (
    SensorDeviceClass,
    SensorEntity,
    SensorStateClass,
)
from homeassistant.core import HomeAssistant
from homeassistant.helpers.entity_platform import AddConfigEntryEntitiesCallback
from homeassistant.util import dt as dt_util

from .coordinator import SoithoConfigEntry, SoithoCoordinator
from .entity import SoithoEntity

PARALLEL_UPDATES = 0


async def async_setup_entry(
    hass: HomeAssistant,
    entry: SoithoConfigEntry,
    async_add_entities: AddConfigEntryEntitiesCallback,
) -> None:
    """Add the sensors."""
    coordinator = entry.runtime_data
    async_add_entities(
        [
            TodaySensor(coordinator),
            OverdueSensor(coordinator),
            NextReminderSensor(coordinator),
        ]
    )


def digest(data: dict[str, Any], member: int) -> str:
    """What a member has to do today, one line each; empty when nothing."""
    lines = []
    for task in data["items"]:
        if task["assigneeId"] not in (0, member):
            continue
        if task["bucket"] == "overdue":
            due = datetime.fromisoformat(task["dueDate"])
            lines.append(f"⚠️ {task['title']} (quá hạn, {due.day}/{due.month})")
        elif task["bucket"] == "today":
            time = ""
            if task["dueAt"]:
                # Already written with the Vietnam offset.
                time = f"{datetime.fromisoformat(task['dueAt']):%H:%M} "
            lines.append(f"• {time}{task['title']}")
    return "\n".join(lines)


class TodaySensor(SoithoEntity, SensorEntity):
    """How many tasks are due today."""

    _attr_translation_key = "today"
    _attr_state_class = SensorStateClass.MEASUREMENT
    # Texts for the notification; not worth keeping in the history.
    _unrecorded_attributes = frozenset({"digest"})

    def __init__(self, coordinator: SoithoCoordinator) -> None:
        """Count today's tasks."""
        super().__init__(coordinator, "sensor", "today_count", "viec_hom_nay")

    @property
    def native_value(self) -> int:
        """Tasks due today and not done yet."""
        return self.coordinator.data["todayCount"]

    @property
    def extra_state_attributes(self) -> dict[str, Any]:
        """The digest of each member, by name."""
        data = self.coordinator.data
        return {"digest": {m["name"]: digest(data, m["id"]) for m in data["members"]}}


class OverdueSensor(SoithoEntity, SensorEntity):
    """How many tasks are overdue."""

    _attr_translation_key = "overdue"
    _attr_state_class = SensorStateClass.MEASUREMENT

    def __init__(self, coordinator: SoithoCoordinator) -> None:
        """Count overdue tasks."""
        super().__init__(coordinator, "sensor", "overdue_count", "viec_qua_han")

    @property
    def native_value(self) -> int:
        """Tasks past their due date."""
        return self.coordinator.data["overdueCount"]


class NextReminderSensor(SoithoEntity, SensorEntity):
    """When Home Assistant reminds next."""

    _attr_translation_key = "next_reminder"
    _attr_device_class = SensorDeviceClass.TIMESTAMP

    def __init__(self, coordinator: SoithoCoordinator) -> None:
        """Show the next reminder."""
        super().__init__(coordinator, "sensor", "next_reminder", "nhac_tiep_theo")

    def _next(self) -> dict[str, Any] | None:
        now = dt_util.utcnow()
        return next(
            (
                r
                for r in self.coordinator.data["reminders"]
                if datetime.fromisoformat(r["at"]) > now
            ),
            None,
        )

    @property
    def native_value(self) -> datetime | None:
        """The moment, or unknown when nobody is reminded here."""
        reminder = self._next()
        return datetime.fromisoformat(reminder["at"]) if reminder else None

    @property
    def extra_state_attributes(self) -> dict[str, Any]:
        """What it is about."""
        reminder = self._next()
        return {"title": reminder["title"] if reminder else None}
