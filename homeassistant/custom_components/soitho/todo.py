"""To-do lists: everything, per person, and by due date for the wall tablet."""

from __future__ import annotations

from collections.abc import Callable
from datetime import date, datetime
from typing import Any

from homeassistant.components.todo import (
    TodoItem,
    TodoItemStatus,
    TodoListEntity,
    TodoListEntityFeature,
)
from homeassistant.core import HomeAssistant, callback
from homeassistant.exceptions import HomeAssistantError, ServiceValidationError
from homeassistant.helpers.entity_platform import AddConfigEntryEntitiesCallback
from homeassistant.util import dt as dt_util, slugify

from .api import SoithoAuthError, SoithoConflictError, SoithoError
from .const import DOMAIN
from .coordinator import SoithoConfigEntry, SoithoCoordinator
from .entity import SoithoEntity

PARALLEL_UPDATES = 1

type Task = dict[str, Any]


async def async_setup_entry(
    hass: HomeAssistant,
    entry: SoithoConfigEntry,
    async_add_entities: AddConfigEntryEntitiesCallback,
) -> None:
    """Add the fixed lists, and one for each member as they appear."""
    coordinator = entry.runtime_data
    async_add_entities(
        [
            SoithoTodoList(coordinator, "all", "viec_chung", lambda _: True),
            SoithoTodoList(
                coordinator, "overdue", "qua_han", lambda t: t["bucket"] == "overdue"
            ),
            # Finished today stays here, so a wrong tap can be undone.
            SoithoTodoList(
                coordinator,
                "today",
                "hom_nay",
                lambda t: t["bucket"] in ("today", "done"),
            ),
            SoithoTodoList(
                coordinator, "week", "bay_ngay_toi", lambda t: t["bucket"] == "week"
            ),
        ]
    )
    added: set[int] = set()

    @callback
    def add_members() -> None:
        new = [m for m in coordinator.data["members"] if m["id"] not in added]
        added.update(m["id"] for m in new)
        async_add_entities(
            SoithoTodoList(
                coordinator,
                f"member_{m['id']}",
                f"viec_cua_{slugify(m['name'])}",
                lambda t, member=m["id"]: t["assigneeId"] in (0, member),
                member=m["name"],
            )
            for m in new
        )

    add_members()
    entry.async_on_unload(coordinator.async_add_listener(add_members))


async def async_set_done(coordinator: SoithoCoordinator, uid: str, done: bool) -> None:
    """Tick or untick on the server, then show what it says."""
    try:
        await coordinator.client.set_done(uid, done)
    except SoithoAuthError as err:
        raise ServiceValidationError(
            translation_domain=DOMAIN, translation_key="read_only"
        ) from err
    except SoithoConflictError as err:
        raise ServiceValidationError(
            translation_domain=DOMAIN, translation_key="moved_on"
        ) from err
    except SoithoError as err:
        raise HomeAssistantError(
            translation_domain=DOMAIN, translation_key="not_saved"
        ) from err
    finally:
        await coordinator.async_refresh()


def _due(task: Task) -> date | datetime | None:
    if task["dueAt"]:
        return dt_util.as_local(datetime.fromisoformat(task["dueAt"]))
    return date.fromisoformat(task["dueDate"]) if task["dueDate"] else None


def _item(task: Task) -> TodoItem:
    who = task["assignee"] or "Cả hai"
    return TodoItem(
        uid=task["uid"],
        summary=("❗ " if task["important"] else "") + task["title"],
        status=TodoItemStatus.COMPLETED
        if task["done"]
        else TodoItemStatus.NEEDS_ACTION,
        due=_due(task),
        description="\n".join(x for x in (who, task["notes"]) if x),
    )


class SoithoTodoList(SoithoEntity, TodoListEntity):
    """A view of the shared list. Tasks are written on the web or in the app."""

    def __init__(
        self,
        coordinator: SoithoCoordinator,
        key: str,
        slug: str,
        shows: Callable[[Task], bool],
        member: str | None = None,
    ) -> None:
        """Show the tasks for which shows(task) is true."""
        super().__init__(coordinator, "todo", key, slug)
        self._shows = shows
        self._attr_translation_key = "member" if member else key
        if member:
            self._attr_translation_placeholders = {"name": member}

    @property
    def supported_features(self) -> TodoListEntityFeature:
        """Ticking, when the code from the website allows it."""
        if self.coordinator.data["canComplete"]:
            return TodoListEntityFeature.UPDATE_TODO_ITEM
        return TodoListEntityFeature(0)

    @property
    def todo_items(self) -> list[TodoItem]:
        """The tasks of this view, in the server's order."""
        return [_item(t) for t in self.coordinator.data["items"] if self._shows(t)]

    async def async_update_todo_item(self, item: TodoItem) -> None:
        """Tick or untick. The text can only be changed on the web or in the app."""
        before = next((x for x in self.todo_items if x.uid == item.uid), None)
        if before is None:
            raise ServiceValidationError(
                translation_domain=DOMAIN, translation_key="moved_on"
            )
        if item.summary not in (None, before.summary):
            raise ServiceValidationError(
                translation_domain=DOMAIN, translation_key="edit_elsewhere"
            )
        if item.status is None or item.status == before.status:
            return
        await async_set_done(
            self.coordinator, item.uid, item.status == TodoItemStatus.COMPLETED
        )
