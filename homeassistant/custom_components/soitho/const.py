"""Constants of the Sói & Thỏ integration."""

from datetime import timedelta

DOMAIN = "soitho"

# A tick on the web or in the app shows on the tablet within a minute.
UPDATE_INTERVAL = timedelta(seconds=60)

# Fired at the exact time of a reminder, for members who chose Home Assistant.
EVENT_REMINDER = "soitho_task_reminder"
# Fired when somebody gives a task to another member.
EVENT_ASSIGNED = "soitho_task_assigned"

SERVICE_COMPLETE_TASK = "complete_task"
ATTR_UID = "uid"
