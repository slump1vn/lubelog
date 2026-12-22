import 'dart:async';

import 'package:soitho/api/generated/soitho_api.dart';
import 'package:soitho/tasks/notifier.dart';
import 'package:soitho/tasks/reminders.dart';

/// Stands in for the phone's notifications.
class FakeNotifier implements ReminderNotifier {
  final controller = StreamController<ReminderResponse>();
  ReminderAccess current = ReminderAccess.exact;
  ReminderAccess granted = ReminderAccess.exact;
  int asked = 0;
  int cancelled = 0;
  List<PlannedReminder> scheduled = [];

  @override
  Stream<ReminderResponse> get responses => controller.stream;
  @override
  Future<void> start() async {}
  @override
  Future<ReminderAccess> access() async => current;
  @override
  Future<ReminderAccess> requestAccess() async {
    asked++;
    return current = granted;
  }

  @override
  Future<void> sync(TaskList list, DateTime now) async =>
      scheduled = planReminders(list, now);
  @override
  Future<void> cancelAll() async {
    cancelled++;
    scheduled = [];
  }
}
