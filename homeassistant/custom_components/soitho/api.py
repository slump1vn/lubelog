"""Client for /api/v1/ha/tasks (contract: wwwroot/api/openapi-ha.json)."""

from __future__ import annotations

import asyncio
from typing import Any

import aiohttp

TIMEOUT = aiohttp.ClientTimeout(total=20)


class SoithoError(Exception):
    """The server could not be reached or gave an unexpected answer."""


class SoithoAuthError(SoithoError):
    """The code is wrong, expired, signed out, or may not do this."""


class SoithoConflictError(SoithoError):
    """The task has already moved on, or is no longer there."""


def split_uid(uid: str) -> tuple[int, str]:
    """Split "5:2026-12-24" into the task and the occurrence; "5" has none."""
    task_id, _, occurrence = uid.partition(":")
    return int(task_id), occurrence


class SoithoClient:
    """Reads the shared tasks and ticks them."""

    def __init__(self, session: aiohttp.ClientSession, url: str, token: str) -> None:
        """Keep the address and the code made on the website."""
        self._session = session
        self._url = url.rstrip("/")
        self._headers = {
            "Authorization": f"Bearer {token}",
            "Accept": "application/json",
        }

    async def get_tasks(self) -> dict[str, Any]:
        """Return the list, the members and the coming reminders."""
        return await self._request("GET", "/api/v1/ha/tasks")

    async def set_done(self, uid: str, done: bool) -> None:
        """Finish or reopen one occurrence. Doing it twice changes nothing."""
        task_id, occurrence = split_uid(uid)
        action = "complete" if done else "reopen"
        await self._request(
            "POST",
            f"/api/v1/ha/tasks/{task_id}/{action}",
            json={"occurrence": occurrence},
        )

    async def _request(self, method: str, path: str, **kwargs: Any) -> Any:
        try:
            # A redirect means a login page or a wrong address, never data.
            async with self._session.request(
                method,
                self._url + path,
                headers=self._headers,
                timeout=TIMEOUT,
                allow_redirects=False,
                **kwargs,
            ) as response:
                if response.status in (401, 403):
                    raise SoithoAuthError(f"{method} {path}: {response.status}")
                if response.status in (404, 409) and method == "POST":
                    raise SoithoConflictError(f"{method} {path}: {response.status}")
                if response.status == 204:
                    return None
                if response.status != 200:
                    raise SoithoError(f"{method} {path}: {response.status}")
                return await response.json()
        except (aiohttp.ClientError, asyncio.TimeoutError, ValueError) as err:
            raise SoithoError(f"{method} {path}: {err!r}") from err
