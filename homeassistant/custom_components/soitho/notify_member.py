"""Sends to a person, on whatever phones they use now."""

from __future__ import annotations

import logging
from typing import Any

from homeassistant.components.notify import DOMAIN as NOTIFY
from homeassistant.const import CONF_WEBHOOK_ID
from homeassistant.core import HomeAssistant, callback
from homeassistant.exceptions import HomeAssistantError
from homeassistant.helpers import issue_registry as ir

from .const import CONF_MEMBER_USERS, DOMAIN
from .coordinator import SoithoConfigEntry

_LOGGER = logging.getLogger(__name__)

MOBILE_APP = "mobile_app"


@callback
def phones_of(hass: HomeAssistant, user_id: str) -> list[str]:
    """The notify actions of the phones where this user is signed in now."""
    entries = [
        entry
        for entry in hass.config_entries.async_loaded_entries(MOBILE_APP)
        if entry.data.get("user_id") == user_id
    ]
    if not entries:
        return []
    # Only here: it brings in much of Home Assistant, which is there by now.
    from homeassistant.components.mobile_app.util import (  # noqa: PLC0415
        get_notify_service,
    )

    return [
        service
        for entry in entries
        if (service := get_notify_service(hass, entry.data[CONF_WEBHOOK_ID]))
    ]


async def async_notify_member(
    hass: HomeAssistant,
    entry: SoithoConfigEntry,
    member: str | None,
    message: dict[str, Any],
) -> None:
    """Send to every phone of a member, or of all of them.

    A phone that fails does not stop the others.
    """
    members = {m["name"]: str(m["id"]) for m in entry.runtime_data.data["members"]}
    linked = entry.options.get(CONF_MEMBER_USERS, {})
    # In order and without doubles, when two members share a user.
    services: dict[str, None] = {}
    for name in [member] if member else members:
        if (user_id := linked.get(members.get(name, ""))) is None:
            _LOGGER.warning("No Home Assistant user is chosen for %s", name)
            continue
        phones = phones_of(hass, user_id)
        if not phones:
            _LOGGER.warning("%s has no phone with the Home Assistant app", name)
        services.update(dict.fromkeys(phones))
    for service in services:
        try:
            await hass.services.async_call(NOTIFY, service, message, blocking=True)
        except HomeAssistantError as err:
            _LOGGER.warning("Not sent with notify.%s: %s", service, err)


@callback
def async_check_members(hass: HomeAssistant, entry: SoithoConfigEntry) -> None:
    """Ask in Settings > Repairs to choose a user for members without one."""
    linked = entry.options.get(CONF_MEMBER_USERS, {})
    missing = [
        m["name"] for m in entry.runtime_data.data["members"] if str(m["id"]) not in linked
    ]
    if not missing:
        ir.async_delete_issue(hass, DOMAIN, "member_users")
        return
    ir.async_create_issue(
        hass,
        DOMAIN,
        "member_users",
        is_fixable=False,
        severity=ir.IssueSeverity.WARNING,
        translation_key="member_users",
        translation_placeholders={"names": ", ".join(missing)},
    )
