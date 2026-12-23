"""Sói & Thỏ: the couple's shared tasks in Home Assistant."""

from __future__ import annotations

import voluptuous as vol

from homeassistant.components.notify import ATTR_DATA, ATTR_MESSAGE, ATTR_TITLE
from homeassistant.config_entries import ConfigEntryState
from homeassistant.const import CONF_TOKEN, CONF_URL, Platform
from homeassistant.core import HomeAssistant, ServiceCall
from homeassistant.exceptions import ServiceValidationError
from homeassistant.helpers import config_validation as cv
from homeassistant.helpers.aiohttp_client import async_get_clientsession
from homeassistant.helpers.typing import ConfigType

from .api import SoithoClient
from .const import (
    ATTR_MEMBER,
    ATTR_UID,
    DOMAIN,
    SERVICE_COMPLETE_TASK,
    SERVICE_NOTIFY_MEMBER,
)
from .coordinator import SoithoConfigEntry, SoithoCoordinator
from .notify_member import async_check_members, async_notify_member
from .todo import async_set_done

PLATFORMS = [Platform.SENSOR, Platform.TODO]

CONFIG_SCHEMA = cv.config_entry_only_config_schema(DOMAIN)

COMPLETE_SCHEMA = vol.Schema(
    {vol.Required(ATTR_UID): cv.matches_regex(r"^\d+(:\d{4}-\d{2}-\d{2})?$")}
)
NOTIFY_SCHEMA = vol.Schema(
    {
        vol.Optional(ATTR_MEMBER): cv.string,
        vol.Required(ATTR_MESSAGE): cv.string,
        vol.Optional(ATTR_TITLE): cv.string,
        vol.Optional(ATTR_DATA): dict,
    }
)


async def async_setup(hass: HomeAssistant, config: ConfigType) -> bool:
    """Register the actions used by the ready-made automations."""

    def loaded() -> SoithoConfigEntry:
        for entry in hass.config_entries.async_entries(DOMAIN):
            if entry.state is ConfigEntryState.LOADED:
                return entry
        raise ServiceValidationError(
            translation_domain=DOMAIN, translation_key="not_loaded"
        )

    async def complete(call: ServiceCall) -> None:
        """Finish a task, for the "Xong" button of a notification.

        todo.update_item only knows the listed occurrence; a reminder can be
        for a later one of a repeating task.
        """
        await async_set_done(loaded().runtime_data, call.data[ATTR_UID], True)

    async def notify(call: ServiceCall) -> None:
        message = dict(call.data)
        await async_notify_member(hass, loaded(), message.pop(ATTR_MEMBER, None), message)

    hass.services.async_register(
        DOMAIN, SERVICE_COMPLETE_TASK, complete, schema=COMPLETE_SCHEMA
    )
    hass.services.async_register(
        DOMAIN, SERVICE_NOTIFY_MEMBER, notify, schema=NOTIFY_SCHEMA
    )
    return True


async def async_setup_entry(hass: HomeAssistant, entry: SoithoConfigEntry) -> bool:
    """Connect to the server and add the lists."""
    client = SoithoClient(
        async_get_clientsession(hass), entry.data[CONF_URL], entry.data[CONF_TOKEN]
    )
    coordinator = SoithoCoordinator(hass, entry, client)
    entry.async_on_unload(coordinator.shutdown_timer)
    await coordinator.async_config_entry_first_refresh()
    entry.runtime_data = coordinator
    await hass.config_entries.async_forward_entry_setups(entry, PLATFORMS)
    async_check_members(hass, entry)
    return True


async def async_unload_entry(hass: HomeAssistant, entry: SoithoConfigEntry) -> bool:
    """Take the lists away again."""
    return await hass.config_entries.async_unload_platforms(entry, PLATFORMS)
