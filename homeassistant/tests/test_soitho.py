"""The integration and the ready-made automations against a fake server."""

from datetime import datetime
from pathlib import Path
from typing import Any

from freezegun.api import FrozenDateTimeFactory
import pytest
from pytest_homeassistant_custom_component.common import (
    MockConfigEntry,
    async_capture_events,
    async_fire_time_changed,
    async_mock_service,
)
from pytest_homeassistant_custom_component.test_util.aiohttp import AiohttpClientMocker
import yaml

from homeassistant.config_entries import SOURCE_USER, ConfigEntryState
from homeassistant.const import CONF_TOKEN, CONF_URL
from homeassistant.core import HomeAssistant
from homeassistant.data_entry_flow import FlowResultType
from homeassistant.exceptions import ServiceValidationError
from homeassistant.helpers import issue_registry as ir
from homeassistant.setup import async_setup_component

from custom_components.soitho.const import (
    CONF_MEMBER_USERS,
    DOMAIN,
    EVENT_ASSIGNED,
    EVENT_REMINDER,
    EVENT_SPEND_REQUEST,
)

URL = "http://app.test:8080"
TASKS = f"{URL}/api/v1/ha/tasks"
TOKEN = "hass_1.secret"
ROOT = Path(__file__).parent.parent


def item(task_id: int, title: str, **changes: Any) -> dict[str, Any]:
    """One task as the server sends it."""
    return {
        "uid": f"{task_id}:2026-12-22",
        "id": task_id,
        "occurrence": "2026-12-22",
        "title": title,
        "notes": "",
        "assigneeId": 0,
        "assignee": "",
        "dueDate": "2026-12-22",
        "dueAt": None,
        "important": False,
        "repeats": False,
        "done": False,
        "bucket": "today",
        "completedAtUtc": None,
        "createdById": 1,
        "createdBy": "Sói",
        **changes,
    }


def answer(*items: dict[str, Any], **changes: Any) -> dict[str, Any]:
    """The whole answer of GET /api/v1/ha/tasks."""
    return {
        "generatedAtUtc": "2026-12-22T01:00:00Z",
        "today": "2026-12-22",
        "canComplete": True,
        "openCount": len(items),
        "todayCount": sum(i["bucket"] == "today" for i in items),
        "overdueCount": sum(i["bucket"] == "overdue" for i in items),
        "members": [
            {"id": 1, "name": "Sói", "reminderChannel": "ha"},
            {"id": 2, "name": "Thỏ", "reminderChannel": "ha"},
        ],
        "items": list(items),
        "reminders": [],
        **changes,
    }


@pytest.fixture(autouse=True)
async def _clock(hass: HomeAssistant, freezer: FrozenDateTimeFactory) -> None:
    await hass.config.async_set_time_zone("Asia/Ho_Chi_Minh")
    hass.config.language = "vi"
    # 08:00 in Vietnam.
    freezer.move_to("2026-12-22T01:00:00Z")


class Server:
    """What the fake server answers now."""

    def __init__(self, hass: HomeAssistant, http: AiohttpClientMocker) -> None:
        """Keep the mocker."""
        self.hass, self.http = hass, http

    def says(self, data: dict[str, Any] | None = None, status: int = 200) -> None:
        """Change the answer to the list."""
        self.http.clear_requests()
        self.http.get(TASKS, json=data, status=status)

    async def start(self, **users: str) -> MockConfigEntry:
        """Set the integration up, with users as {"m<member id>": user id}."""
        entry = MockConfigEntry(
            domain=DOMAIN,
            unique_id=URL,
            data={CONF_URL: URL, CONF_TOKEN: TOKEN},
            options={CONF_MEMBER_USERS: {k[1:]: v for k, v in users.items()}},
        )
        entry.add_to_hass(self.hass)
        await self.hass.config_entries.async_setup(entry.entry_id)
        await self.hass.async_block_till_done()
        return entry


@pytest.fixture
def server(hass: HomeAssistant, aioclient_mock: AiohttpClientMocker) -> Server:
    """A fake server."""
    return Server(hass, aioclient_mock)


async def later(hass: HomeAssistant, freezer: FrozenDateTimeFactory, at: str) -> None:
    """Move the clock and let everything run."""
    freezer.move_to(at)
    async_fire_time_changed(hass, datetime.fromisoformat(at))
    await hass.async_block_till_done(wait_background_tasks=True)


async def phone(hass: HomeAssistant, name: str, user_id: str) -> MockConfigEntry:
    """Sign a phone in, the way the Home Assistant app does."""
    entry = MockConfigEntry(
        domain="mobile_app",
        data={
            "app_data": {"push_token": "t", "push_url": f"http://push.test/{name}"},
            "app_id": "io.homeassistant.test",
            "app_name": "Home Assistant",
            "app_version": "1",
            "device_id": name,
            "device_name": name,
            "manufacturer": "x",
            "model": "x",
            "os_name": "x",
            "os_version": "1",
            "supports_encryption": False,
            "user_id": user_id,
            "webhook_id": f"hook-{name}",
        },
        title=name,
    )
    entry.add_to_hass(hass)
    await hass.config_entries.async_setup(entry.entry_id)
    await hass.async_block_till_done()
    return entry


async def items(hass: HomeAssistant, entity_id: str) -> list[dict[str, Any]]:
    """Read a list the way the dashboard does."""
    result = await hass.services.async_call(
        "todo", "get_items", {"entity_id": entity_id}, blocking=True,
        return_response=True,
    )
    return result[entity_id]["items"]


async def test_lists_and_sensors(hass: HomeAssistant, server: Server) -> None:
    """Each list shows its part, with the ids the dashboard uses."""
    server.says(
        answer(
            item(1, "Đóng tiền điện", dueAt="2026-12-22T17:00:00+07:00"),
            item(2, "Gọi bà", assigneeId=2, assignee="Thỏ", bucket="overdue",
                 uid="2:2026-12-20", dueDate="2026-12-20", important=True),
            item(3, "Rửa xe", assigneeId=1, assignee="Sói", bucket="week",
                 uid="3:2026-12-25", dueDate="2026-12-25"),
            item(4, "Mua sữa", uid="4", dueDate=None, bucket="none"),
            item(5, "Đổ rác", done=True, bucket="done"),
        )
    )
    await server.start()

    async def titles(name: str) -> list[str]:
        return [i["summary"] for i in await items(hass, f"todo.soitho_{name}")]

    assert len(await titles("viec_chung")) == 5
    assert await titles("qua_han") == ["❗ Gọi bà"]
    assert await titles("hom_nay") == ["Đóng tiền điện", "Đổ rác"]
    assert await titles("bay_ngay_toi") == ["Rửa xe"]
    assert "❗ Gọi bà" not in await titles("viec_cua_soi")
    assert "Rửa xe" not in await titles("viec_cua_tho")
    first = (await items(hass, "todo.soitho_viec_chung"))[0]
    assert first["due"] == "2026-12-22T17:00:00+07:00"
    assert first["description"] == "Cả hai"
    today = hass.states.get("sensor.soitho_viec_hom_nay")
    assert today.state == "1"
    assert today.attributes["digest"] == {
        "Sói": "• 17:00 Đóng tiền điện",
        "Thỏ": "• 17:00 Đóng tiền điện\n⚠️ Gọi bà (quá hạn, 20/12)",
    }
    assert hass.states.get("sensor.soitho_viec_qua_han").state == "1"
    assert today.name == "Việc nhà Số việc hôm nay"


async def test_tick_and_undo(hass: HomeAssistant, server: Server) -> None:
    """A tap is sent with its occurrence; the text cannot be changed here."""
    server.says(answer(item(1, "Đổ rác")))
    await server.start()
    server.http.post(f"{TASKS}/1/complete", status=204)
    server.http.post(f"{TASKS}/1/reopen", status=204)

    async def update(**data: Any) -> None:
        await hass.services.async_call(
            "todo", "update_item",
            {"entity_id": "todo.soitho_hom_nay", "item": "1:2026-12-22", **data},
            blocking=True,
        )

    await update(status="completed")
    posts = [c for c in server.http.mock_calls if c[0] == "POST"]
    assert str(posts[0][1]).endswith("/tasks/1/complete")
    assert posts[0][2] == {"occurrence": "2026-12-22"}
    assert posts[0][3]["Authorization"] == f"Bearer {TOKEN}"
    with pytest.raises(ServiceValidationError):
        await update(rename="Khác")

    # The server says it moved on: tell the person.
    server.says(answer(item(1, "Đổ rác")))
    server.http.post(f"{TASKS}/1/complete", status=409)
    with pytest.raises(ServiceValidationError):
        await update(status="completed")


async def test_read_only_code(hass: HomeAssistant, server: Server) -> None:
    """Without the permission nothing can be ticked."""
    server.says(answer(item(1, "Đổ rác"), canComplete=False))
    await server.start()
    assert hass.states.get("todo.soitho_viec_chung").attributes["supported_features"] == 0


async def test_reminders_once_at_their_time(
    hass: HomeAssistant, server: Server, freezer: FrozenDateTimeFactory
) -> None:
    """On time, both of the same minute, never twice, also after a restart."""
    events = async_capture_events(hass, EVENT_REMINDER)

    def reminder(key: str, at: str, members: list[int]) -> dict[str, Any]:
        return {
            "key": key, "at": at, "uid": "1:2026-12-22", "title": key,
            "text": "09:00 hôm nay", "memberIds": members,
        }

    data = answer(
        item(1, "Họp"),
        reminders=[
            reminder("old", "2026-12-22T07:30:00+07:00", [1]),
            reminder("a", "2026-12-22T08:00:30+07:00", [1]),
            reminder("b", "2026-12-22T08:00:30+07:00", [1, 2]),
            reminder("c", "2026-12-22T09:00:00+07:00", [2]),
        ],
    )
    server.says(data)
    entry = await server.start()
    assert not events, "what was due before installing is not repeated"
    state = hass.states.get("sensor.soitho_nhac_tiep_theo")
    assert state.state == "2026-12-22T01:00:30+00:00"

    await later(hass, freezer, "2026-12-22T01:00:31+00:00")
    assert [e.data["title"] for e in events] == ["a", "b"]
    assert events[1].data["members"] == ["Sói", "Thỏ"]
    await later(hass, freezer, "2026-12-22T01:02:00+00:00")
    assert len(events) == 2

    # Home Assistant is off at 9:00 and back at 9:10.
    await hass.config_entries.async_unload(entry.entry_id)
    await later(hass, freezer, "2026-12-22T02:10:00+00:00")
    assert len(events) == 2
    await hass.config_entries.async_setup(entry.entry_id)
    await hass.async_block_till_done()
    assert [e.data["title"] for e in events] == ["a", "b", "c"]


async def test_new_task_told_to_the_other_one(
    hass: HomeAssistant, server: Server, freezer: FrozenDateTimeFactory
) -> None:
    """The person who made the task is not told, and nobody is told twice."""
    events = async_capture_events(hass, EVENT_ASSIGNED)
    old = item(1, "Có sẵn")
    server.says(answer(old))
    await server.start()
    new = [
        item(2, "Cho cả hai"),
        item(3, "Cho mình", assigneeId=1),
        item(4, "Cho Thỏ", assigneeId=2),
    ]
    server.says(answer(old, *new))
    await later(hass, freezer, "2026-12-22T01:01:05+00:00")
    assert [(e.data["title"], e.data["members"]) for e in events] == [
        ("Cho cả hai", ["Thỏ"]),
        ("Cho Thỏ", ["Thỏ"]),
    ]
    # Moves to its next occurrence.
    server.says(answer(old, item(2, "Cho cả hai", uid="2:2026-12-23")))
    await later(hass, freezer, "2026-12-22T01:02:10+00:00")
    assert len(events) == 2


def spend(request_id: str, **changes: Any) -> dict[str, Any]:
    """One request to spend, as the server sends it."""
    return {
        "id": request_id,
        "requesterId": 1,
        "requester": "Sói",
        "amount": 2500000,
        "purpose": "Sửa máy giặt",
        "fund": "Chi tiêu chung",
        "createdAtUtc": "2026-12-22T01:00:30Z",
        "waitingIds": [2],
        **changes,
    }


async def test_spend_request_told_once_to_the_partner(
    hass: HomeAssistant, server: Server, freezer: FrozenDateTimeFactory
) -> None:
    """The partner hears of it once; one that was there before the install is not news."""
    events = async_capture_events(hass, EVENT_SPEND_REQUEST)
    server.says(answer(spendRequests=[spend("old")]))
    await server.start()
    server.says(answer(spendRequests=[spend("old"), spend("new")]))
    await later(hass, freezer, "2026-12-22T01:01:05+00:00")
    assert [(e.data["id"], e.data["members"], e.data["amount"]) for e in events] == [
        ("new", ["Thỏ"], 2500000)
    ]
    await later(hass, freezer, "2026-12-22T01:02:10+00:00")
    assert len(events) == 1


async def test_config_flow(hass: HomeAssistant, server: Server) -> None:
    """The address is tidied, the code is tried first, a new one can be given."""
    server.says(status=401)
    result = await hass.config_entries.flow.async_init(
        DOMAIN, context={"source": SOURCE_USER}
    )

    async def fill(url: str) -> dict[str, Any]:
        return await hass.config_entries.flow.async_configure(
            result["flow_id"], {CONF_URL: url, CONF_TOKEN: f"Bearer {TOKEN} "}
        )

    assert (await fill("app.test"))["errors"] == {CONF_URL: "invalid_url"}
    assert (await fill(URL))["errors"] == {"base": "invalid_auth"}
    server.says(status=404)
    assert (await fill(URL))["errors"] == {"base": "cannot_connect"}
    server.says(answer())
    done = await fill(f"{URL}/api/v1/ha/summary?withinDays=14")
    assert done["type"] is FlowResultType.CREATE_ENTRY
    assert done["data"] == {CONF_URL: URL, CONF_TOKEN: TOKEN}
    await hass.async_block_till_done()

    entry = hass.config_entries.async_entries(DOMAIN)[0]
    server.says(status=401)
    await entry.runtime_data.async_refresh()
    await hass.async_block_till_done()
    flow = hass.config_entries.flow.async_progress()[0]
    assert flow["step_id"] == "reauth_confirm"
    server.says(answer())
    result = await hass.config_entries.flow.async_configure(
        flow["flow_id"], {CONF_TOKEN: "hass_2.new"}
    )
    await hass.async_block_till_done()
    assert result["reason"] == "reauth_successful"
    assert entry.data[CONF_TOKEN] == "hass_2.new"
    assert entry.state is ConfigEntryState.LOADED


async def test_ready_made_automations(
    hass: HomeAssistant, server: Server, freezer: FrozenDateTimeFactory
) -> None:
    """packages/soitho_viec_nha.yaml sends the right thing to the right phone."""
    package = yaml.safe_load(
        (ROOT / "packages" / "soitho_viec_nha.yaml").read_text(encoding="utf-8")
    )
    await phone(hass, "iphone_soi", "user-soi")
    await phone(hass, "iphone_tho", "user-tho")
    old = item(1, "Đổ rác")
    server.says(answer(old))
    await server.start(m1="user-soi", m2="user-tho")
    soi = async_mock_service(hass, "notify", "mobile_app_iphone_soi")
    tho = async_mock_service(hass, "notify", "mobile_app_iphone_tho")
    assert await async_setup_component(hass, "script", {"script": package["script"]})
    assert await async_setup_component(
        hass, "automation", {"automation": package["automation"]}
    )
    await hass.async_block_till_done()
    assert len(hass.states.async_entity_ids("automation")) == 5

    reminder = {
        "key": "k", "at": "2026-12-22T09:00:00+07:00", "uid": "1:2026-12-22",
        "title": "Đổ rác", "text": "09:00 hôm nay", "memberIds": [1],
    }
    server.says(
        answer(
            old,
            item(2, "Mua hoa", assigneeId=2, dueAt="2026-12-24T18:30:00+07:00"),
            reminders=[reminder],
        )
    )
    await later(hass, freezer, "2026-12-22T01:01:05+00:00")
    assert not soi
    assert tho[0].data["title"] == "🆕 Sói thêm việc mới"
    assert tho[0].data["message"] == "Mua hoa (24/12 18:30)"
    assert tho[0].data["data"]["actions"] == []

    server.says(answer(old, spendRequests=[spend("s1")]))
    await later(hass, freezer, "2026-12-22T01:02:10+00:00")
    assert not soi
    assert tho[-1].data["title"] == "🙋 Sói xin chi 2.500.000 ₫"
    assert tho[-1].data["message"] == "Sửa máy giặt (Chi tiêu chung). Mở app Sói & Thỏ để trả lời."
    server.says(
        answer(
            old,
            item(2, "Mua hoa", assigneeId=2, dueAt="2026-12-24T18:30:00+07:00"),
            reminders=[reminder],
        )
    )
    await later(hass, freezer, "2026-12-22T01:03:20+00:00")

    await later(hass, freezer, "2026-12-22T02:00:01+00:00")
    assert len(tho) == 2  # the new task, and the request to spend
    assert soi[0].data["title"] == "⏰ Đổ rác"
    assert soi[0].data["message"] == "Hạn 09:00 hôm nay"
    button = soi[0].data["data"]["actions"][0]
    assert button == {"action": "SOITHO_XONG|1:2026-12-22", "title": "Xong"}

    server.http.post(f"{TASKS}/1/complete", status=204)
    hass.bus.async_fire("mobile_app_notification_action", {"action": "OTHER"})
    hass.bus.async_fire("mobile_app_notification_action", button)
    await hass.async_block_till_done()
    posts = [c for c in server.http.mock_calls if c[0] == "POST"]
    assert [p[2] for p in posts] == [{"occurrence": "2026-12-22"}]

    server.says(answer(old))
    await later(hass, freezer, "2026-12-22T02:05:00+00:00")
    await later(hass, freezer, "2026-12-23T00:00:00+00:00")
    assert soi[-1].data["title"] == "📋 Việc hôm nay"
    assert soi[-1].data["message"] == "• Đổ rác"


async def test_new_phone_needs_no_change(hass: HomeAssistant, server: Server) -> None:
    """Notifications follow the user, not the name of the phone."""
    old = await phone(hass, "Phone A", "user-soi")
    await phone(hass, "Phone C", "user-tho")
    server.says(answer())
    await server.start(m1="user-soi", m2="user-tho")

    async def sent(**data: Any) -> list[str]:
        server.http.clear_requests()
        for name in ("Phone A", "Phone B", "Phone C"):
            server.http.post(f"http://push.test/{name}", json={}, status=201)
        await hass.services.async_call(
            DOMAIN, "notify_member", {"message": "x", **data}, blocking=True
        )
        return sorted(c[1].path for c in server.http.mock_calls)

    assert await sent(member="Sói") == ["/Phone A"]
    await phone(hass, "Phone B", "user-soi")
    assert await sent(member="Sói") == ["/Phone A", "/Phone B"]
    await hass.config_entries.async_remove(old.entry_id)
    await hass.async_block_till_done()
    assert await sent(member="Sói") == ["/Phone B"]
    assert await sent() == ["/Phone B", "/Phone C"]
    assert await sent(member="Ai đó") == []


async def test_choose_who_is_who(hass: HomeAssistant, server: Server) -> None:
    """Asked for in Repairs until every member has a user."""
    user = await hass.auth.async_create_user("sói")
    other = await hass.auth.async_create_user("Khác")
    server.says(answer())
    entry = await server.start()
    issues = ir.async_get(hass)
    assert issues.async_get_issue(DOMAIN, "member_users").translation_placeholders == {
        "names": "Sói, Thỏ"
    }
    form = await hass.config_entries.options.async_init(entry.entry_id)
    suggested = {
        str(k): (k.description or {}).get("suggested_value")
        for k in form["data_schema"].schema
    }
    assert suggested == {"Sói": user.id, "Thỏ": None}
    await hass.config_entries.options.async_configure(
        form["flow_id"], {"Sói": user.id, "Thỏ": other.id}
    )
    await hass.async_block_till_done()
    assert entry.options == {CONF_MEMBER_USERS: {"1": user.id, "2": other.id}}
    assert entry.state is ConfigEntryState.LOADED
    assert issues.async_get_issue(DOMAIN, "member_users") is None


def test_dashboard_uses_real_entities() -> None:
    """The tablet page names the lists the integration makes."""
    dashboard = yaml.safe_load(
        (ROOT / "dashboards" / "soitho.yaml").read_text(encoding="utf-8")
    )
    view = next(v for v in dashboard["views"] if v.get("path") == "viec-nha")
    lists = [c for s in view["sections"] for c in s["cards"] if c["type"] == "todo-list"]
    assert [c["entity"] for c in lists] == [
        "todo.soitho_qua_han",
        "todo.soitho_hom_nay",
        "todo.soitho_bay_ngay_toi",
    ]
    assert all(c["hide_create"] and c["item_tap_action"] == "toggle" for c in lists)
