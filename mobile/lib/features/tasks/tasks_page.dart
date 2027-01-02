import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/finance_providers.dart';
import '../../data/task_providers.dart';
import '../../shared/dates.dart';
import '../../shared/widgets.dart';
import '../../tasks/notifier.dart';
import '../../tasks/reminders.dart';
import 'task_form_page.dart';
import 'task_note_page.dart';
import 'task_tile.dart';

/// The shared to-do list of the couple.
class TasksPage extends ConsumerStatefulWidget {
  const TasksPage({super.key});

  @override
  ConsumerState<TasksPage> createState() => _TasksPageState();
}

class _TasksPageState extends ConsumerState<TasksPage> {
  /// A member id, or null for everybody's tasks.
  int? _person;

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(tasksProvider);
    final list = async.value?.value;
    final now = ref.watch(nowProvider)();
    return Scaffold(
      appBar: AppBar(
        title: const Text('Việc nhà'),
        actions: [
          if (list != null)
            IconButton(
              key: const Key('task-note'),
              tooltip: 'Đọc ghi chép viết tay',
              onPressed: () => openTaskNote(context, list),
              icon: const Icon(Icons.document_scanner_outlined),
            ),
          if (list != null)
            IconButton(
              key: const Key('task-settings'),
              tooltip: 'Nhắc việc của tôi',
              onPressed: () => showModalBottomSheet<void>(
                context: context,
                showDragHandle: true,
                isScrollControlled: true,
                builder: (_) => const ReminderSettingsSheet(),
              ),
              icon: const Icon(Icons.notifications_outlined),
            ),
        ],
      ),
      floatingActionButton: list == null
          ? null
          : FloatingActionButton.extended(
              key: const Key('task-add'),
              onPressed: () => openTaskForm(context, list, null),
              icon: const Icon(Icons.add),
              label: const Text('Thêm việc'),
            ),
      body: RefreshIndicator(
        onRefresh: ref.read(tasksProvider.notifier).refresh,
        child: switch (async) {
          AsyncValue(:final value?) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              if (value.offline) OfflineNote(savedAt: value.savedAt, now: now),
              Padding(
                // Room for the button below the last task.
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 96),
                child: _content(value.value),
              ),
            ],
          ),
          AsyncValue(:final error?) => MessageView.error(
            error,
            onRetry: () => ref.invalidate(tasksProvider),
          ),
          _ => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }

  Widget _content(TaskList list) {
    final person = list.members.any((m) => m.id == _person) ? _person : null;
    final open = [
      for (final t in list.open)
        if (person == null || t.assigneeId == 0 || t.assigneeId == person) t,
    ];
    final groups = [
      (TaskBucket.overdue, 'Quá hạn'),
      (TaskBucket.today, 'Hôm nay'),
      (TaskBucket.week, '7 ngày tới'),
      (TaskBucket.later, 'Sau đó'),
      (TaskBucket.none, 'Chưa có ngày'),
    ];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _AccessNote(list),
        if (list.members.length > 1)
          Wrap(
            spacing: 8,
            children: [
              ChoiceChip(
                label: const Text('Tất cả'),
                selected: person == null,
                onSelected: (_) => setState(() => _person = null),
              ),
              for (final m in list.members)
                ChoiceChip(
                  key: ValueKey('task-person-${m.id}'),
                  label: Text(m.name),
                  selected: person == m.id,
                  onSelected: (_) => setState(() => _person = m.id),
                ),
            ],
          ),
        if (open.isEmpty)
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 48),
            child: Column(
              children: [
                Icon(Icons.task_alt, size: 48),
                SizedBox(height: 12),
                Text('Chưa có việc nào cần làm.', textAlign: TextAlign.center),
              ],
            ),
          ),
        for (final (bucket, title) in groups)
          if (open.where((t) => t.bucket == bucket).toList() case final tasks
              when tasks.isNotEmpty) ...[
            SectionTitle('$title (${tasks.length})'),
            Card(
              child: Column(
                children: [for (final t in tasks) TaskTile(t, list: list)],
              ),
            ),
          ],
        const SizedBox(height: 16),
        if (list.done.isNotEmpty)
          ExpansionTile(
            key: const Key('tasks-done'),
            title: Text('Đã xong (${list.done.length})'),
            children: [for (final d in list.done) _DoneTile(d)],
          ),
        if (list.deleted.isNotEmpty)
          ExpansionTile(
            key: const Key('tasks-bin'),
            title: Text('Thùng rác (${list.deleted.length})'),
            subtitle: const Text('Xóa hẳn sau 30 ngày'),
            children: [
              for (final t in list.deleted)
                ListTile(
                  title: Text(t.title),
                  trailing: TextButton(
                    key: ValueKey('task-restore-${t.id}'),
                    onPressed: () => runTaskChange(
                      context,
                      () => ref.read(tasksProvider.notifier).restore(t.id),
                      done: 'Đã khôi phục: ${t.title}',
                    ),
                    child: const Text('Khôi phục'),
                  ),
                ),
            ],
          ),
      ],
    );
  }
}

class _DoneTile extends ConsumerWidget {
  const _DoneTile(this.d);
  final TaskDone d;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return ListTile(
      title: Text(d.title),
      subtitle: Text('${d.completedBy} · ${shortMoment(d.completedAtUtc)}'),
      trailing: d.canReopen
          ? TextButton(
              key: ValueKey('task-reopen-${d.taskId}'),
              onPressed: () => runTaskChange(
                context,
                () => ref
                    .read(tasksProvider.notifier)
                    .reopen(d.taskId, d.occurrence),
              ),
              child: const Text('Hoàn tác'),
            )
          : null,
    );
  }
}

/// Asks to allow notifications, only when I am reminded by the app and there
/// is something to be reminded of.
class _AccessNote extends ConsumerWidget {
  const _AccessNote(this.list);
  final TaskList list;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final access = ref.watch(reminderAccessProvider).value;
    if (access == null ||
        access == ReminderAccess.exact ||
        !remindsInApp(list) ||
        !list.open.any((t) => t.reminderMinutes.isNotEmpty)) {
      return const SizedBox.shrink();
    }
    final off = access == ReminderAccess.off;
    return Card(
      key: const Key('reminder-access'),
      child: ListTile(
        leading: const Icon(Icons.notifications_off_outlined),
        title: Text(
          off ? 'Máy này chưa cho app nhắc việc' : 'Nhắc việc có thể đến trễ',
        ),
        subtitle: Text(
          off
              ? 'Bật thông báo để app nhắc đúng lúc.'
              : 'Cho phép "Chuông báo và lời nhắc" để app nhắc đúng giờ.',
        ),
        trailing: TextButton(
          onPressed: () => allowReminders(context, ref),
          child: Text(off ? 'Bật' : 'Cho phép'),
        ),
      ),
    );
  }
}

/// Asks the phone for permission and schedules again with what it gave.
Future<void> allowReminders(BuildContext context, WidgetRef ref) async {
  final messenger = ScaffoldMessenger.of(context);
  final notifier = ref.read(tasksProvider.notifier);
  ReminderAccess access;
  try {
    access = await ref.read(reminderNotifierProvider).requestAccess();
  } on Object {
    access = ReminderAccess.off;
  }
  if (access == ReminderAccess.off) {
    // After a refusal the phone does not ask again.
    messenger.showSnackBar(
      const SnackBar(
        content: Text(
          'Máy đang chặn thông báo. Mở Cài đặt của máy, mục Thông báo, để bật cho Sói & Thỏ.',
        ),
      ),
    );
  }
  if (context.mounted) ref.invalidate(reminderAccessProvider);
  await notifier.refresh();
}

/// Where I get reminders at the exact time: only one place, so that nothing
/// rings twice.
class ReminderSettingsSheet extends ConsumerWidget {
  const ReminderSettingsSheet({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(tasksProvider).value?.value;
    if (list == null) return const SizedBox.shrink();
    final inApp = remindsInApp(list);
    Future<void> choose(TaskSettingsReminderChannel channel) async {
      final ok = await runTaskChange(
        context,
        () => ref.read(tasksProvider.notifier).saveChannel(channel),
        done: 'Đã lưu.',
      );
      if (ok && context.mounted) Navigator.pop(context);
    }

    return SafeArea(
      child: RadioGroup<bool>(
        groupValue: inApp,
        onChanged: (app) => choose(
          app ?? true
              ? TaskSettingsReminderChannel.app
              : TaskSettingsReminderChannel.ha,
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
              child: Text(
                'Nhắc việc của tôi qua',
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            const RadioListTile<bool>(
              key: Key('channel-app'),
              value: true,
              title: Text('App Sói & Thỏ'),
              subtitle: Text(
                'Máy tự nhắc, kể cả khi mất mạng. Nên mở app vài ngày một lần để có việc mới.',
              ),
            ),
            const RadioListTile<bool>(
              key: Key('channel-ha'),
              value: false,
              title: Text('Home Assistant'),
              subtitle: Text(
                'Home Assistant gửi thông báo tới điện thoại của bạn.',
              ),
            ),
            const SizedBox(height: 16),
          ],
        ),
      ),
    );
  }
}
