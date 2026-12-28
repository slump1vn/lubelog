#!/usr/bin/env python3
"""Checks the MCP tools on a running server, with the current protocol and the older handshake. Called by smoke-auth.sh."""
import json
import sys
import urllib.request
import uuid

base, auth, user_name, other_id = sys.argv[1], sys.argv[2].split(": ", 1)[1], sys.argv[3], int(sys.argv[4])
NEW, OLD = "2026-07-28", "2025-11-25"


def call(method, params, version, name=None):
    params = dict(params)
    headers = {
        "Authorization": auth,
        "Content-Type": "application/json",
        "Accept": "application/json, text/event-stream",
        "MCP-Protocol-Version": version,
    }
    if version == NEW:
        params["_meta"] = {
            "io.modelcontextprotocol/protocolVersion": version,
            "io.modelcontextprotocol/clientCapabilities": {},
            "io.modelcontextprotocol/clientInfo": {"name": "smoke", "version": "1"},
        }
        headers["Mcp-Method"] = method
        if name:
            headers["Mcp-Name"] = name
    body = json.dumps({"jsonrpc": "2.0", "id": 1, "method": method, "params": params}).encode()
    with urllib.request.urlopen(urllib.request.Request(f"{base}/mcp", body, headers), timeout=20) as answer:
        text = answer.read().decode()
    if text.lstrip().startswith("{"):
        return json.loads(text)
    return json.loads([x[5:] for x in text.splitlines() if x.startswith("data:")][-1])


def tool(name, arguments, version=NEW, refused=False):
    result = call("tools/call", {"name": name, "arguments": arguments}, version, name)["result"]
    assert bool(result.get("isError")) == refused, (name, result)
    return result["content"][0]["text"] if refused else result["structuredContent"]


found = call("server/discover", {}, NEW)
assert "tools" in found["result"]["capabilities"], found
hello = call("initialize", {"protocolVersion": OLD, "capabilities": {}, "clientInfo": {"name": "smoke", "version": "1"}}, OLD)
assert hello["result"]["protocolVersion"] == OLD, hello
for version in (NEW, OLD):
    names = {x["name"] for x in call("tools/list", {}, version)["result"]["tools"]}
    assert names == {"list_tasks", "add_task", "update_task", "complete_task", "reopen_task", "delete_task", "restore_task"}, names
    listing = tool("list_tasks", {}, version)
    assert any(x["id"] == other_id for x in listing["open"]), listing

member = listing["members"][0]["name"]
new = {"title": "Smoke MCP", "assignee": member.upper(), "dueDate": "2030-01-14", "repeat": "FREQ=MONTHLY;INTERVAL=6;BYMONTHDAY=14;UNTIL=20310114",
       "reminderMinutes": [10080, 1440, 0], "idempotencyKey": str(uuid.uuid4())}
task = tool("add_task", new)
assert task["assignee"] == member and task["createdBy"].startswith(f"{user_name} · "), task
assert tool("add_task", new)["id"] == task["id"], "a retry added a second task"
assert "everyone" in tool("add_task", {"title": "x", "assignee": "nobody"}, refused=True)
changed = tool("update_task", {"id": task["id"], "version": task["version"], "notes": "n", "assignee": "everyone"})
assert changed["title"] == "Smoke MCP" and changed["notes"] == "n" and changed["assigneeId"] == 0 and changed["reminderMinutes"] == [0, 1440, 10080], changed
assert "changed" in tool("update_task", {"id": task["id"], "version": task["version"], "title": "late"}, refused=True)
assert tool("complete_task", {"id": task["id"], "occurrence": "2030-01-14"})["dueDate"] == "2030-07-14"
assert tool("reopen_task", {"id": task["id"], "occurrence": "2030-01-14"})["dueDate"] == "2030-01-14"
tool("delete_task", {"id": task["id"]})
assert "not found" in tool("complete_task", {"id": task["id"], "occurrence": "2030-01-14"}, refused=True)
tool("restore_task", {"id": task["id"]})
tool("delete_task", {"id": task["id"]})
