import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/task_providers.dart';
import '../../shared/widgets.dart';
import 'task_tile.dart';

/// "Việc hôm nay" on the overview: what is overdue or due today, for me or
/// for both. Takes no room when there is nothing.
class TodayTasksCard extends ConsumerWidget {
  const TodayTasksCard({super.key});

  static const _shown = 5;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(tasksProvider).value?.value;
    if (list == null) return const SizedBox.shrink();
    final due = [
      for (final t in list.open)
        if ((t.bucket == TaskBucket.overdue || t.bucket == TaskBucket.today) &&
            (t.assigneeId == 0 || t.assigneeId == list.myId))
          t,
    ];
    if (due.isEmpty) return const SizedBox.shrink();
    return Column(
      key: const Key('today-tasks'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SectionTitle(
          'Việc hôm nay',
          trailing: TextButton(
            onPressed: () => context.go('/tasks'),
            child: Text(
              due.length > _shown ? 'Xem cả ${due.length} việc' : 'Xem tất cả',
            ),
          ),
        ),
        Card(
          child: Column(
            children: [
              for (final t in due.take(_shown)) TaskTile(t, list: list),
            ],
          ),
        ),
      ],
    );
  }
}
