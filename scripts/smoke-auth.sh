#!/usr/bin/env bash
# End-to-end check of sign-in, device sessions, the app's OAuth flow and API v1 against a running
# server with a fresh data folder. Used by CI; run locally with: scripts/smoke-auth.sh http://127.0.0.1:5080
set -euo pipefail
BASE="${1:-http://127.0.0.1:5080}"
WORK="$(mktemp -d)"
WEB="$WORK/web.txt"
CLIENT=soitho-ios
REDIRECT='vn.digifusion.finance:/oauth/callback'
USER_NAME=smoke-admin
USER_PASS="$(python3 -c 'import secrets; print(secrets.token_urlsafe(18))')"

fail() { echo "FAIL: $*" >&2; exit 1; }
pass() { echo "ok - $*"; }
json() { python3 -c "import json,sys; d=json.load(sys.stdin); print(eval(sys.argv[1], {'d': d}))" "$1"; }
status() { curl -s -o /dev/null -w '%{http_code}' "$@"; }
location() { tr -d '\r' | sed -n 's/^[Ll]ocation: //p'; }

# 1. With no login set up every visitor is the admin; create the login, which turns sign-in on.
curl -sf -X POST "$BASE/Login/CreateLoginCreds" --data-urlencode "userName=$USER_NAME" --data-urlencode "password=$USER_PASS" | grep -q true || fail "create login"
sleep 2 # the server reloads its configuration file
[ "$(status "$BASE/api/v1/me")" = 401 ] || fail "API without a token must be 401"
curl -s "$BASE/api/v1/me" -o "$WORK/401.json" -w '%{content_type}' | grep -q 'application/problem+json' || fail "401 must be problem+json"
pass "sign-in is required and API errors are problem details"

# 2. Cookie login: HttpOnly + SameSite, and a wrong password is refused.
curl -s -X POST "$BASE/Login/Login" --data-urlencode "userName=$USER_NAME" --data-urlencode "password=wrong" | json 'd["success"]' | grep -q False || fail "wrong password accepted"
curl -s -c "$WEB" -D "$WORK/login-headers.txt" -X POST "$BASE/Login/Login" --data-urlencode "userName=$USER_NAME" --data-urlencode "password=$USER_PASS" | json 'd["success"]' | grep -q True || fail "login"
grep -i '^set-cookie: ACCESS_TOKEN=' "$WORK/login-headers.txt" | grep -iq 'httponly' || fail "login cookie not HttpOnly"
grep -i '^set-cookie: ACCESS_TOKEN=' "$WORK/login-headers.txt" | grep -iq 'samesite=lax' || fail "login cookie not SameSite=Lax"
[ "$(status -b "$WEB" "$BASE/Home/GetUserSessionsModal")" = 200 ] || fail "device list"
pass "cookie login with HttpOnly and SameSite=Lax"

# 3. The login page refuses to send people to another site afterwards.
curl -s "$BASE/Login/Index?redirectURL=https://example.com/" | grep -q "example.com" && fail "open redirect"
pass "no redirect to other sites"

# 4. OAuth: authorize (consent page), allow, exchange the code with PKCE.
VERIFIER="$(python3 -c 'import secrets; print(secrets.token_urlsafe(48))')"
CHALLENGE="$(python3 -c 'import sys,hashlib,base64; print(base64.urlsafe_b64encode(hashlib.sha256(sys.argv[1].encode()).digest()).decode().rstrip("="))' "$VERIFIER")"
AUTH_URL="$BASE/oauth/authorize?response_type=code&client_id=$CLIENT&redirect_uri=$(python3 -c 'import urllib.parse,sys; print(urllib.parse.quote(sys.argv[1], safe=""))' "$REDIRECT")&state=xyz&code_challenge=$CHALLENGE&code_challenge_method=S256"
[ "$(status "$AUTH_URL")" = 302 ] || fail "authorize without login must send to the login page"
curl -s -b "$WEB" -c "$WEB" "$AUTH_URL" -o "$WORK/consent.html"
TOKEN_FIELD="$(python3 -c 'import re,sys; print(re.search(r"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", open(sys.argv[1]).read()).group(1))' "$WORK/consent.html")" || fail "consent page"
[ "$(status -b "$WEB" -X POST "$BASE/oauth/authorize" --data-urlencode "client_id=$CLIENT" --data-urlencode "redirect_uri=$REDIRECT" --data-urlencode "code_challenge=$CHALLENGE" --data-urlencode "decision=allow")" = 400 ] || fail "consent without the antiforgery token must fail"
LOCATION="$(curl -s -b "$WEB" -c "$WEB" -o /dev/null -D - -X POST "$BASE/oauth/authorize" \
  --data-urlencode "__RequestVerificationToken=$TOKEN_FIELD" --data-urlencode "client_id=$CLIENT" --data-urlencode "redirect_uri=$REDIRECT" \
  --data-urlencode "state=xyz" --data-urlencode "code_challenge=$CHALLENGE" --data-urlencode "decision=allow" | location)"
case "$LOCATION" in "$REDIRECT?code="*"&state=xyz&iss="*) ;; *) fail "consent redirect: $LOCATION" ;; esac
CODE="$(python3 -c 'import sys,urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlsplit(sys.argv[1]).query)["code"][0])' "$LOCATION")"
[ "$(status -X POST "$BASE/oauth/token" -d grant_type=authorization_code -d client_id=$CLIENT --data-urlencode "redirect_uri=$REDIRECT" --data-urlencode "code=$CODE" --data-urlencode "code_verifier=${VERIFIER}x")" = 400 ] || fail "wrong verifier accepted"
pass "consent needs login and antiforgery; a wrong PKCE verifier is refused"

# the code was spent by the failed try above, so start again.
curl -s -b "$WEB" -c "$WEB" "$AUTH_URL" -o "$WORK/consent.html"
TOKEN_FIELD="$(python3 -c 'import re,sys; print(re.search(r"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", open(sys.argv[1]).read()).group(1))' "$WORK/consent.html")"
LOCATION="$(curl -s -b "$WEB" -c "$WEB" -o /dev/null -D - -X POST "$BASE/oauth/authorize" \
  --data-urlencode "__RequestVerificationToken=$TOKEN_FIELD" --data-urlencode "client_id=$CLIENT" --data-urlencode "redirect_uri=$REDIRECT" \
  --data-urlencode "state=xyz" --data-urlencode "code_challenge=$CHALLENGE" --data-urlencode "decision=allow" | location)"
CODE="$(python3 -c 'import sys,urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlsplit(sys.argv[1]).query)["code"][0])' "$LOCATION")"
curl -s -D "$WORK/token-headers.txt" -X POST "$BASE/oauth/token" -d grant_type=authorization_code -d client_id=$CLIENT --data-urlencode "redirect_uri=$REDIRECT" \
  --data-urlencode "code=$CODE" --data-urlencode "code_verifier=$VERIFIER" --data-urlencode "device_name=CI iPhone" -o "$WORK/token1.json"
grep -iq '^cache-control: no-store' "$WORK/token-headers.txt" || fail "token answer must not be cached"
ACCESS="$(json 'd["access_token"]' < "$WORK/token1.json")"; REFRESH1="$(json 'd["refresh_token"]' < "$WORK/token1.json")"
[ "$(json 'd["expires_in"]' < "$WORK/token1.json")" = 900 ] || fail "access token lifetime"
[ "$(status -X POST "$BASE/oauth/token" -d grant_type=authorization_code -d client_id=$CLIENT --data-urlencode "redirect_uri=$REDIRECT" --data-urlencode "code=$CODE" --data-urlencode "code_verifier=$VERIFIER")" = 400 ] || fail "a code worked twice"
pass "code exchanged once for tokens"

# 5. API v1 with the access token; tokens do not open web pages.
curl -sf -H "Authorization: Bearer $ACCESS" "$BASE/api/v1/me" | json 'd["userName"]' | grep -q "$USER_NAME" || fail "me"
curl -sf -H "Authorization: Bearer $ACCESS" "$BASE/api/v1/finance/dashboard" | json '"cycle" in d and "account" in d' | grep -q True || fail "dashboard"
curl -sf -H "Authorization: Bearer $ACCESS" "$BASE/api/v1/finance/transactions?limit=5" | json '"items" in d' | grep -q True || fail "transactions"
[ "$(status -H "Authorization: Bearer $ACCESS" "$BASE/api/v1/finance/transactions?cursor=nonsense")" = 400 ] || fail "bad cursor"
[ "$(status -H "Authorization: Bearer $ACCESS" "$BASE/Home/GetUserSessionsModal")" != 200 ] || fail "a token opened a web page"
[ "$(status -H "Authorization: Bearer not-a-token" "$BASE/api/v1/me")" = 401 ] || fail "forged token"
pass "API v1 answers with the token, and only the API does"

# 5b. Shared tasks: a retry adds one, a stale change is refused, pressing done twice counts once.
AUTH="Authorization: Bearer $ACCESS"; JSON="Content-Type: application/json"
TASK='{"title":"Smoke","dueDate":"2030-01-31","repeat":"FREQ=MONTHLY;BYMONTHDAY=-1","reminderMinutes":[0]}'
[ "$(status -b "$WEB" -X POST "$BASE/api/v1/tasks" -H "$JSON" -d "$TASK")" = 403 ] || fail "a cookie alone added a task"
ID="$(curl -sf -X POST "$BASE/api/v1/tasks" -H "$AUTH" -H "$JSON" -H "Idempotency-Key: smoke-task-1" -d "$TASK" | json 'd["id"]')" || fail "add task"
[ "$(status -X POST "$BASE/api/v1/tasks" -H "$AUTH" -H "$JSON" -H "Idempotency-Key: smoke-task-1" -d "$TASK")" = 200 ] || fail "retry must return the first task"
[ "$(status -X PUT "$BASE/api/v1/tasks/$ID" -H "$AUTH" -H "$JSON" -d "$TASK")" = 428 ] || fail "If-Match must be required"
[ "$(status -X PUT "$BASE/api/v1/tasks/$ID" -H "$AUTH" -H "$JSON" -H 'If-Match: "99"' -d "$TASK")" = 412 ] || fail "stale task change accepted"
for i in 1 2; do curl -sf -X POST "$BASE/api/v1/tasks/$ID/complete" -H "$AUTH" -H "$JSON" -d '{"occurrence":"2030-01-31"}' | json 'd["dueDate"]' | grep -q 2030-02-28 || fail "complete $i"; done
curl -sf -H "$AUTH" "$BASE/api/v1/tasks" | json '(len(d["open"]), len(d["done"]))' | grep -q '(1, 1)' || fail "task list"
HA="$(curl -sf -b "$WEB" -X POST "$BASE/Home/CreateHomeAssistantToken" | json 'd["message"]')"
curl -sf -H "Authorization: Bearer $HA" "$BASE/api/v1/ha/tasks" | json 'd["openCount"]' | grep -q 1 || fail "Home Assistant tasks"
[ "$(status -H "Authorization: Bearer $HA" "$BASE/api/v1/tasks")" = 401 ] || fail "a Home Assistant code read the app API"
[ "$(status -X POST -H "Authorization: Bearer $HA" -H "$JSON" -d '{"occurrence":"2030-02-28"}' "$BASE/api/v1/ha/tasks/$ID/complete")" = 401 ] || fail "a read-only Home Assistant code finished a task"
HA2="$(curl -sf -b "$WEB" -X POST "$BASE/Home/CreateHomeAssistantToken" -d canCompleteTasks=true | json 'd["message"]')"
for i in 1 2; do [ "$(status -X POST -H "Authorization: Bearer $HA2" -H "$JSON" -d '{"occurrence":"2030-02-28"}' "$BASE/api/v1/ha/tasks/$ID/complete")" = 204 ] || fail "Home Assistant complete $i"; done
[ "$(status -X POST -H "Authorization: Bearer $HA2" -H "$JSON" -d '{"occurrence":"2030-02-28"}' "$BASE/api/v1/ha/tasks/$ID/reopen")" = 204 ] || fail "Home Assistant reopen"
[ "$(status -X POST -H "Authorization: Bearer $HA2" -H "$JSON" -d "$TASK" "$BASE/api/v1/tasks")" = 401 ] || fail "a Home Assistant code added a task"
[ "$(status -X DELETE -H "$AUTH" "$BASE/api/v1/tasks/$ID")" = 204 ] || fail "delete task"
pass "shared tasks for the app and Home Assistant"

# 5c. A bot code reaches the shared tasks, through REST and MCP, and nothing else.
BOT="Authorization: Bearer $(curl -sf -b "$WEB" -X POST "$BASE/Home/CreateBotToken" --data-urlencode "name=Smoke bot" | json 'd["message"]')"
[ "$(status -b "$WEB" -X POST "$BASE/mcp" -H "$JSON" -d '{}')" = 403 ] || fail "a cookie opened MCP"
curl -s -o /dev/null -D - -X POST "$BASE/mcp" -H "$JSON" -d '{}' | tr -d '\r' > "$WORK/mcp401.txt"
grep -q ' 401' "$WORK/mcp401.txt" || fail "MCP without a token must be 401"
grep -i '^www-authenticate:' "$WORK/mcp401.txt" | grep -q "resource_metadata=\"$BASE/.well-known/oauth-protected-resource/mcp\"" || fail "MCP must say where to sign in"
[ "$(curl -sf "$BASE/.well-known/oauth-protected-resource/mcp" | json 'd["resource"]')" = "$BASE/mcp" ] || fail "protected resource metadata"
[ "$(status -X POST "$BASE/mcp" -H "$AUTH" -H "$JSON" -d '{}')" = 401 ] || fail "an app token opened MCP"
for path in me me/sessions finance/dashboard finance/budget health ha/tasks; do [ "$(status -H "$BOT" "$BASE/api/v1/$path")" = 401 ] || fail "a bot code opened $path"; done
[ "$(status -X PUT "$BASE/api/v1/tasks/settings" -H "$BOT" -H "$JSON" -d '{"reminderChannel":"ha"}')" = 401 ] || fail "a bot code changed settings"
[ "$(status -H "$BOT" "$BASE/Home/GetUserSessionsModal")" != 200 ] || fail "a bot code opened a web page"
BOTID="$(curl -sf -X POST "$BASE/api/v1/tasks" -H "$BOT" -H "$JSON" -d "$TASK" | json 'd["id"]')" || fail "bot adds a task"
curl -sf -H "$BOT" "$BASE/api/v1/tasks/$BOTID" | json 'd["createdBy"]' | grep -q "$USER_NAME · Smoke bot" || fail "the history must name the bot"
python3 "$(dirname "$0")/smoke-mcp.py" "$BASE" "$BOT" "$USER_NAME" "$BOTID" || fail "MCP tools"
[ "$(status -X POST "$BASE/mcp" -H "$BOT" -H "Origin: https://example.com" -H "$JSON" -d '{}')" = 403 ] || fail "another website called MCP"
pass "a bot code works on the shared tasks only"

# 5d. Claude signs in through OAuth; its token opens MCP and nothing else.
CB='https://claude.ai/api/mcp/auth_callback'
claude_url() { echo "$BASE/oauth/authorize?response_type=code&client_id=soitho-claude&redirect_uri=$(python3 -c 'import urllib.parse,sys; print(urllib.parse.quote(sys.argv[1], safe=""))' "$1")&state=abc&scope=tasks&code_challenge=$CHALLENGE&code_challenge_method=S256&resource=$2"; }
[ -z "$(curl -s -b "$WEB" -o /dev/null -D - "$(claude_url https://example.com/cb "$BASE/mcp")" | location)" ] || fail "redirect to an unknown address"
curl -s -b "$WEB" -o /dev/null -D - "$(claude_url "$CB" https://example.com/mcp)" | location | grep -q 'error=invalid_target' || fail "a token for another resource"
curl -s -b "$WEB" -c "$WEB" "$(claude_url "$CB" "$BASE/mcp")" -o "$WORK/consent.html"
grep -q 'claude\.ai</strong>' "$WORK/consent.html" || fail "consent must show where it goes back to"
TOKEN_FIELD="$(python3 -c 'import re,sys; print(re.search(r"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", open(sys.argv[1]).read()).group(1))' "$WORK/consent.html")"
LOCATION="$(curl -s -b "$WEB" -c "$WEB" -o /dev/null -D - -X POST "$BASE/oauth/authorize" --data-urlencode "__RequestVerificationToken=$TOKEN_FIELD" \
  -d client_id=soitho-claude --data-urlencode "redirect_uri=$CB" -d state=abc --data-urlencode "code_challenge=$CHALLENGE" -d decision=allow | location)"
CODE="$(python3 -c 'import sys,urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlsplit(sys.argv[1]).query)["code"][0])' "$LOCATION")"
curl -sf -X POST "$BASE/oauth/token" -d grant_type=authorization_code -d client_id=soitho-claude --data-urlencode "redirect_uri=$CB" --data-urlencode "resource=$BASE/mcp" \
  --data-urlencode "code=$CODE" --data-urlencode "code_verifier=$VERIFIER" -o "$WORK/claude.json" || fail "Claude code exchange"
CLAUDE="Authorization: Bearer $(json 'd["access_token"]' < "$WORK/claude.json")"
for path in me tasks finance/dashboard; do [ "$(status -H "$CLAUDE" "$BASE/api/v1/$path")" = 401 ] || fail "Claude opened $path"; done
python3 "$(dirname "$0")/smoke-mcp.py" "$BASE" "$CLAUDE" "$USER_NAME" "$BOTID" || fail "MCP tools for Claude"
[ "$(status -X DELETE -H "$BOT" "$BASE/api/v1/tasks/$BOTID")" = 204 ] || fail "bot deletes its task"
pass "Claude signs in and reaches the shared tasks only"

# 6. Refresh rotates; the old refresh token coming back ends the app session.
curl -sf -X POST "$BASE/oauth/token" -d grant_type=refresh_token -d client_id=$CLIENT --data-urlencode "refresh_token=$REFRESH1" -o "$WORK/token2.json" || fail "refresh"
ACCESS2="$(json 'd["access_token"]' < "$WORK/token2.json")"; REFRESH2="$(json 'd["refresh_token"]' < "$WORK/token2.json")"
[ "$REFRESH1" != "$REFRESH2" ] || fail "refresh token did not rotate"
[ "$(status -H "Authorization: Bearer $ACCESS2" "$BASE/api/v1/me")" = 200 ] || fail "new access token"
[ "$(status -X POST "$BASE/oauth/token" -d grant_type=refresh_token -d client_id=$CLIENT --data-urlencode "refresh_token=$REFRESH1")" = 400 ] || fail "old refresh token accepted"
[ "$(status -H "Authorization: Bearer $ACCESS2" "$BASE/api/v1/me")" = 401 ] || fail "session not ended after refresh token reuse"
[ "$(status -X POST "$BASE/oauth/token" -d grant_type=refresh_token -d client_id=$CLIENT --data-urlencode "refresh_token=$REFRESH2")" = 400 ] || fail "newest refresh token still works after reuse"
pass "refresh tokens rotate and reuse ends the session"

# 7. Signing out the web session on the server: the old cookie stops working.
curl -s -b "$WEB" -X POST "$BASE/Login/LogOut" -o /dev/null
[ "$(status -b "$WEB" "$BASE/Home/GetUserSessionsModal")" = 302 ] || fail "cookie still works after logout"
pass "logout ends the session on the server"

# 8. Rate limit on the sign-in.
for i in $(seq 1 12); do code="$(status -X POST "$BASE/Login/Login" --data-urlencode "userName=$USER_NAME" --data-urlencode "password=wrong$i")"; done
[ "$code" = 429 ] || fail "no rate limit on sign-in (last answer $code)"
pass "sign-in is rate limited"
# 9. Discovery documents.
curl -sf "$BASE/.well-known/oauth-authorization-server" | json 'd["code_challenge_methods_supported"]' | grep -q S256 || fail "OAuth metadata"
curl -sf "$BASE/api/openapi-v1.json" | json 'd["openapi"]' | grep -q '^3\.1' || fail "OpenAPI file"
[ "$(status "$BASE/.well-known/apple-app-site-association")" = 404 ] || fail "apple-app-site-association must be 404 while LUBELOGGER_IOS_APP_ID is unset"
pass "OAuth metadata, OpenAPI and apple-app-site-association"
echo "all checks passed"
