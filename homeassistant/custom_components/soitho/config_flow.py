"""Set up with the server's address and a code made on the website."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any

import voluptuous as vol
from yarl import URL

from homeassistant.config_entries import (
    ConfigEntry,
    ConfigFlow,
    ConfigFlowResult,
    OptionsFlowWithReload,
)
from homeassistant.const import CONF_TOKEN, CONF_URL
from homeassistant.core import callback
from homeassistant.helpers.aiohttp_client import async_get_clientsession
from homeassistant.helpers.selector import (
    SelectOptionDict,
    SelectSelector,
    SelectSelectorConfig,
    SelectSelectorMode,
    TextSelector,
    TextSelectorConfig,
    TextSelectorType,
)

from .api import SoithoAuthError, SoithoClient, SoithoError
from .const import CONF_MEMBER_USERS, DOMAIN

TOKEN = TextSelector(TextSelectorConfig(type=TextSelectorType.PASSWORD))
USER_SCHEMA = vol.Schema(
    {
        vol.Required(CONF_URL): TextSelector(
            TextSelectorConfig(type=TextSelectorType.URL)
        ),
        vol.Required(CONF_TOKEN): TOKEN,
    }
)


def clean_token(text: str) -> str:
    """Accept the code with or without the word Bearer in front."""
    return text.strip().removeprefix("Bearer ").strip()


def clean_url(text: str) -> str | None:
    """Return scheme, host and port only; None when it is no web address."""
    try:
        url = URL(text.strip())
        if url.scheme not in ("http", "https") or not url.host:
            return None
        return str(url.origin())
    except ValueError:
        return None


class SoithoConfigFlow(ConfigFlow, domain=DOMAIN):
    """Ask for the address and the code, and try them."""

    VERSION = 1

    @staticmethod
    @callback
    def async_get_options_flow(config_entry: ConfigEntry) -> MemberUsersFlow:
        """Choose who is who."""
        return MemberUsersFlow()

    async def _error(self, url: str, token: str) -> str | None:
        client = SoithoClient(async_get_clientsession(self.hass), url, token)
        try:
            await client.get_tasks()
        except SoithoAuthError:
            return "invalid_auth"
        except SoithoError:
            return "cannot_connect"
        return None

    async def async_step_user(
        self, user_input: dict[str, Any] | None = None
    ) -> ConfigFlowResult:
        """First set-up."""
        errors: dict[str, str] = {}
        if user_input is not None:
            token = clean_token(user_input[CONF_TOKEN])
            if (url := clean_url(user_input[CONF_URL])) is None:
                errors[CONF_URL] = "invalid_url"
            else:
                await self.async_set_unique_id(url)
                self._abort_if_unique_id_configured()
                if error := await self._error(url, token):
                    errors["base"] = error
                else:
                    return self.async_create_entry(
                        title="Việc nhà", data={CONF_URL: url, CONF_TOKEN: token}
                    )
        return self.async_show_form(
            step_id="user",
            data_schema=self.add_suggested_values_to_schema(USER_SCHEMA, user_input),
            errors=errors,
        )

    async def async_step_reauth(
        self, entry_data: Mapping[str, Any]
    ) -> ConfigFlowResult:
        """The code expired after a year or was signed out."""
        return await self.async_step_reauth_confirm()

    async def async_step_reauth_confirm(
        self, user_input: dict[str, Any] | None = None
    ) -> ConfigFlowResult:
        """Ask for a new code."""
        errors: dict[str, str] = {}
        if user_input is not None:
            entry = self._get_reauth_entry()
            token = clean_token(user_input[CONF_TOKEN])
            if error := await self._error(entry.data[CONF_URL], token):
                errors["base"] = error
            else:
                return self.async_update_reload_and_abort(
                    entry, data_updates={CONF_TOKEN: token}
                )
        return self.async_show_form(
            step_id="reauth_confirm",
            data_schema=vol.Schema({vol.Required(CONF_TOKEN): TOKEN}),
            errors=errors,
        )

    async def async_step_reconfigure(
        self, user_input: dict[str, Any] | None = None
    ) -> ConfigFlowResult:
        """Change the address or the code, e.g. for one that may tick tasks."""
        entry = self._get_reconfigure_entry()
        errors: dict[str, str] = {}
        if user_input is not None:
            token = clean_token(user_input[CONF_TOKEN])
            if (url := clean_url(user_input[CONF_URL])) is None:
                errors[CONF_URL] = "invalid_url"
            elif error := await self._error(url, token):
                errors["base"] = error
            else:
                return self.async_update_reload_and_abort(
                    entry,
                    unique_id=url,
                    data_updates={CONF_URL: url, CONF_TOKEN: token},
                )
        return self.async_show_form(
            step_id="reconfigure",
            data_schema=self.add_suggested_values_to_schema(
                USER_SCHEMA, user_input or {CONF_URL: entry.data[CONF_URL]}
            ),
            errors=errors,
        )


class MemberUsersFlow(OptionsFlowWithReload):
    """Choose the Home Assistant user of each member, for notifications."""

    async def async_step_init(
        self, user_input: dict[str, Any] | None = None
    ) -> ConfigFlowResult:
        """One field for each member, labelled with their name."""
        if not hasattr(self.config_entry, "runtime_data"):
            return self.async_abort(reason="not_loaded")
        members = {
            m["name"]: str(m["id"])
            for m in self.config_entry.runtime_data.data["members"]
        }
        if user_input is not None:
            return self.async_create_entry(
                data={
                    CONF_MEMBER_USERS: {
                        members[name]: user
                        for name, user in user_input.items()
                        if name in members
                    }
                }
            )
        users = {
            user.id: user.name or user.id
            for user in await self.hass.auth.async_get_users()
            if user.is_active and not user.system_generated
        }
        chosen = self.config_entry.options.get(CONF_MEMBER_USERS, {})
        by_name = {name.casefold(): user for user, name in users.items()}
        suggested = {
            name: chosen.get(member) or by_name.get(name.casefold())
            for name, member in members.items()
        }
        select = SelectSelector(
            SelectSelectorConfig(
                options=[
                    SelectOptionDict(value=user, label=name)
                    for user, name in users.items()
                ],
                mode=SelectSelectorMode.DROPDOWN,
            )
        )
        return self.async_show_form(
            step_id="init",
            data_schema=self.add_suggested_values_to_schema(
                vol.Schema({vol.Optional(name): select for name in members}), suggested
            ),
        )
