import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/generated/soitho_api.dart';
import '../app/providers.dart';
import '../auth/auth_controller.dart';
import '../tasks/notifier.dart';
import 'cached.dart';
import 'finance_providers.dart';

final tasksProvider = AsyncNotifierProvider<TasksNotifier, Cached<TaskList>>(
  TasksNotifier.new,
);

/// The shared to-do list. Every fresh copy from the server also updates the
/// reminders scheduled on this phone.
class TasksNotifier extends SnapshotNotifier<TaskList> {
  @override
  String get cacheKey => 'tasks';

  @override
  Future<TaskList> fetch(ApiClient api) async {
    final list = await api.getTasks();
    unawaited(_schedule(list));
    return list;
  }

  @override
  TaskList decode(Map<String, Object?> json) => TaskList.fromJson(json);
  @override
  Map<String, Object?> encode(TaskList value) => value.toJson();

  Future<void> _schedule(TaskList list) async {
    // An answer that arrives after signing out must not leave reminders.
    if (ref.read(authControllerProvider) is! SignedIn) return;
    try {
      await ref
          .read(reminderNotifierProvider)
          .sync(list, ref.read(nowProvider)());
    } on Object catch (e) {
      // The list still works; the page shows when reminders are off.
      debugPrint('Reminders could not be scheduled: $e');
    }
  }

  ApiClient get _api => ref.read(apiProvider);

  /// Runs a change, then loads the list again, also after a failure: the
  /// other person may have changed it in the meantime.
  Future<T> _change<T>(Future<T> Function() change) async {
    try {
      return await change();
    } finally {
      await refresh();
    }
  }

  Future<void> complete(int id, String? occurrence) => _change(
    () => _api.completeTask(
      id: id,
      body: TaskOccurrenceRequest(occurrence: occurrence ?? ''),
    ),
  );

  Future<void> reopen(int id, String? occurrence) => _change(
    () => _api.reopenTask(
      id: id,
      body: TaskOccurrenceRequest(occurrence: occurrence ?? ''),
    ),
  );

  /// Use the same [idempotencyKey] when retrying the same new task.
  Future<void> add(TaskInput input, {required String idempotencyKey}) =>
      _change(() => _api.addTask(body: input, idempotencyKey: idempotencyKey));

  /// Adds the tasks a reading of a handwritten note found, after the person
  /// checked them. A task that fails is listed in the answer.
  Future<TaskBatchResult> addMany(
    List<TaskInput> inputs, {
    required String idempotencyKey,
  }) => _change(
    () => _api.addTasksBatch(
      idempotencyKey: idempotencyKey,
      body: TaskBatchRequest(key: idempotencyKey, tasks: inputs),
    ),
  );

  /// Fails with 412 when the task is no longer at this version.
  Future<void> edit(Task task, TaskInput input) => _change(
    () =>
        _api.updateTask(id: task.id, ifMatch: '"${task.version}"', body: input),
  );

  Future<void> delete(int id) => _change(() => _api.deleteTask(id: id));

  Future<void> restore(int id) => _change(() => _api.restoreTask(id: id));

  Future<void> saveChannel(TaskSettingsReminderChannel channel) => _change(
    () => _api.saveTaskSettings(body: TaskSettings(reminderChannel: channel)),
  );
}
