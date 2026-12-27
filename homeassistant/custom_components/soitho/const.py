"""Constants of the Sói & Thỏ integration."""

from datetime import timedelta

DOMAIN = "soitho"

# A tick on the web or in the app shows on the tablet within a minute.
UPDATE_INTERVAL = timedelta(seconds=60)

# Fired at the exact time of a reminder, for members who chose Home Assistant.
EVENT_REMINDER = "soitho_task_reminder"
# Fired when somebody gives a task to another member.
EVENT_ASSIGNED = "soitho_task_assigned"

# Fired once when somebody asks the other to agree to a shared expense.
EVENT_SPEND_REQUEST = "soitho_spend_request"

SERVICE_COMPLETE_TASK = "complete_task"
ATTR_UID = "uid"

SERVICE_NOTIFY_MEMBER = "notify_member"
ATTR_MEMBER = "member"
# Option: member id on the server (as text) to Home Assistant user id. Ids, so
# that neither a new name nor a new phone breaks it.
CONF_MEMBER_USERS = "member_users"
