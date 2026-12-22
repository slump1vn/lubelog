import 'dart:convert';

import '../api/generated/soitho_api.dart';
import '../shared/dates.dart';

/// iOS keeps only the 64 nearest scheduled notifications of an app; staying
/// below leaves room for the snoozed ones.
const maxScheduledReminders = 50;

/// How long "Nhắc lại sau 1 giờ" waits.
const snoozeDelay = Duration(hours: 1);

/// The occurrence of a task a notification is about. Travels in the
/// notification's payload and comes back when it is tapped.
class ReminderTarget {
  const ReminderTarget({
    required this.taskId,
    required this.dueDate,
    required this.title,
    required this.body,
  });

  final int taskId;

  /// yyyy-MM-dd.
  final String dueDate;
  final String title;
  final String body;

  String encode() =>
      jsonEncode({'id': taskId, 'due': dueDate, 'title': title, 'body': body});

  static ReminderTarget? decode(String? payload) {
    if (payload == null) return null;
    try {
      final json = jsonDecode(payload) as Map<String, Object?>;
      return ReminderTarget(
        taskId: json['id']! as int,
        dueDate: json['due']! as String,
        title: json['title']! as String,
        body: json['body']! as String,
      );
    } on Object {
      return null;
    }
  }

  /// The one snoozed notification of this occurrence.
  int get snoozeId => 0x40000000 | _hash('$taskId:$dueDate');
}

/// One notification to schedule on the phone.
class PlannedReminder {
  const PlannedReminder(this.target, this.at);

  final ReminderTarget target;

  /// UTC.
  final DateTime at;

  /// The same reminder keeps its id, so scheduling again replaces it.
  int get id =>
      _hash('${target.taskId}:${target.dueDate}@${at.millisecondsSinceEpoch}');
}

/// FNV-1a cut to 30 bits: notification ids are 32-bit, and the 31st bit marks
/// a snoozed one. String.hashCode may differ between runs of the app.
int _hash(String text) {
  var hash = 0x811c9dc5;
  for (final unit in utf8.encode(text)) {
    hash = ((hash ^ unit) * 0x01000193) & 0xffffffff;
  }
  return hash & 0x3fffffff;
}

bool isSnoozeId(int id) => id & 0x40000000 != 0;

/// True when this person chose to be reminded by the app.
bool remindsInApp(TaskList list) => list.members.any(
  (m) =>
      m.id == list.myId && m.reminderChannel == TaskMemberReminderChannel.app,
);

/// "17:00 hôm nay", "ngày mai", "25/12": when it is due, seen on [seenOn].
String dueText(String dueDate, String? dueTime, String seenOn) {
  final days = daysBetween(seenOn, dueDate);
  final day = switch (days) {
    0 => 'hôm nay',
    1 => 'ngày mai',
    _ => shortDay(dueDate),
  };
  return dueTime == null ? day : '$dueTime $day';
}

/// The notifications this phone should have: my tasks and the shared ones,
/// the nearest first. Empty when I am reminded by Home Assistant.
List<PlannedReminder> planReminders(TaskList list, DateTime now) {
  if (!remindsInApp(list)) return const [];
  final planned = [
    for (final task in list.open)
      if (task.assigneeId == 0 || task.assigneeId == list.myId)
        for (final r in task.reminders)
          if (r.atUtc.isAfter(now.toUtc()))
            PlannedReminder(
              ReminderTarget(
                taskId: task.id,
                dueDate: r.dueDate,
                title: task.title,
                body:
                    'Hạn ${dueText(r.dueDate, task.dueTime, vietnamDay(r.atUtc))}',
              ),
              r.atUtc,
            ),
  ]..sort((a, b) => a.at.compareTo(b.at));
  return planned.take(maxScheduledReminders).toList();
}

/// Snoozed notifications that no longer make sense: the occurrence is done,
/// moved or deleted, or reminders now come from Home Assistant.
bool keepsSnooze(TaskList list, ReminderTarget target) =>
    remindsInApp(list) &&
    list.open.any(
      (t) =>
          t.id == target.taskId &&
          (t.dueDate == target.dueDate ||
              t.reminders.any((r) => r.dueDate == target.dueDate)) &&
          (t.assigneeId == 0 || t.assigneeId == list.myId),
    );
