import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/cached.dart';
import '../../data/task_providers.dart';
import '../../shared/dates.dart';
import 'task_form_page.dart';

/// Runs a change of the list and says how it went.
Future<bool> runTaskChange(
  BuildContext context,
  Future<void> Function() change, {
  String? done,
  SnackBarAction? action,
}) async {
  final messenger = ScaffoldMessenger.of(context);
  void say(String text, [SnackBarAction? action]) => messenger
    ..hideCurrentSnackBar()
    ..showSnackBar(
      SnackBar(content: Text(text), action: action, persist: false),
    );
  try {
    await change();
    if (done != null) say(done, action);
    return true;
  } on Object catch (e) {
    say(describeError(e));
    return false;
  }
}

/// One open task: the circle finishes it, the rest opens it.
class TaskTile extends ConsumerStatefulWidget {
  const TaskTile(this.task, {super.key, required this.list});

  final Task task;
  final TaskList list;

  @override
  ConsumerState<TaskTile> createState() => _TaskTileState();
}

class _TaskTileState extends ConsumerState<TaskTile> {
  bool _busy = false;

  Future<void> _complete() async {
    final task = widget.task;
    final notifier = ref.read(tasksProvider.notifier);
    final messengerContext = context;
    setState(() => _busy = true);
    await runTaskChange(
      messengerContext,
      () => notifier.complete(task.id, task.dueDate),
      done: 'Đã xong: ${task.title}',
      action: SnackBarAction(
        label: 'Hoàn tác',
        onPressed: () => notifier.reopen(task.id, task.dueDate).ignore(),
      ),
    );
    if (mounted) setState(() => _busy = false);
  }

  @override
  Widget build(BuildContext context) {
    final task = widget.task;
    final theme = Theme.of(context);
    final overdue = task.bucket == TaskBucket.overdue;
    final due = task.dueDate;
    final details = [
      if (due != null)
        [dueDayLabel(due, widget.list.today), ?task.dueTime].join(' '),
      if (task.assigneeId == 0) 'Cả hai' else task.assignee,
      if (task.repeatText.isNotEmpty) task.repeatText,
    ].join(' · ');
    return ListTile(
      key: ValueKey('task-${task.id}'),
      leading: IconButton(
        key: ValueKey('task-done-${task.id}'),
        tooltip: 'Đánh dấu xong: ${task.title}',
        onPressed: _busy ? null : _complete,
        icon: Icon(_busy ? Icons.check_circle : Icons.circle_outlined),
      ),
      title: Text.rich(
        TextSpan(
          children: [
            if (task.important)
              WidgetSpan(
                alignment: PlaceholderAlignment.middle,
                child: Padding(
                  padding: const EdgeInsets.only(right: 4),
                  child: Icon(
                    Icons.priority_high,
                    size: 18,
                    color: theme.colorScheme.error,
                    semanticLabel: 'Quan trọng',
                  ),
                ),
              ),
            TextSpan(text: task.title),
          ],
        ),
      ),
      subtitle: Text(
        details,
        style: overdue ? TextStyle(color: theme.colorScheme.error) : null,
      ),
      trailing: task.reminderMinutes.isEmpty
          ? null
          : const Icon(
              Icons.notifications_none,
              size: 18,
              semanticLabel: 'Có nhắc',
            ),
      onTap: () => openTaskForm(context, widget.list, task),
    );
  }
}
