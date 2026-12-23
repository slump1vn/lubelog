import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/task_providers.dart';
import '../../shared/dates.dart';
import '../../shared/money.dart';
import '../tasks/task_tile.dart';
import '../transactions/transaction_tile.dart';
import 'overview_cards.dart';

/// The frame of every card on the overview: a title row that opens the
/// detail, and a body. With [bodyOpens] the whole card is one tap target.
class DashboardWidget extends StatelessWidget {
  const DashboardWidget({
    super.key,
    required this.title,
    required this.icon,
    required this.route,
    required this.child,
    this.badge,
    this.bodyOpens = true,
  });

  final String title;
  final IconData icon;
  final String route;
  final Widget child;
  final String? badge;
  final bool bodyOpens;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final header = InkWell(
      onTap: () => context.go(route),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 12, 8, 4),
        child: Row(
          children: [
            Icon(icon, size: 20, color: theme.colorScheme.primary),
            const SizedBox(width: 8),
            Expanded(child: Text(title, style: theme.textTheme.titleSmall)),
            if (badge != null)
              Padding(
                padding: const EdgeInsets.only(right: 4),
                child: Text(
                  badge!,
                  style: theme.textTheme.labelMedium?.copyWith(
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
            Icon(
              Icons.chevron_right,
              semanticLabel: 'Xem chi tiết $title',
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ],
        ),
      ),
    );
    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          header,
          if (bodyOpens)
            InkWell(onTap: () => context.go(route), child: child)
          else
            child,
        ],
      ),
    );
  }
}

/// "Việc cần làm": everything open for both of them, whoever it is for.
class TasksWidget extends ConsumerWidget {
  const TasksWidget({super.key});

  static const _shown = 4;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(tasksProvider).value?.value;
    final theme = Theme.of(context);
    final open = list?.open ?? const <Task>[];
    final urgent = open
        .where(
          (t) => t.bucket == TaskBucket.overdue || t.bucket == TaskBucket.today,
        )
        .length;
    return DashboardWidget(
      key: const Key('tasks-widget'),
      title: 'Việc cần làm của hai vợ chồng',
      icon: Icons.check_circle_outline,
      route: '/tasks',
      badge: list == null
          ? null
          : open.isEmpty
          ? null
          : urgent > 0
          ? '$urgent hôm nay · ${open.length} việc'
          : '${open.length} việc',
      bodyOpens: false,
      child: list == null
          ? const Padding(
              padding: EdgeInsets.all(16),
              child: Text('Đang tải danh sách việc…'),
            )
          : open.isEmpty
          ? Padding(
              padding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
              child: Text(
                'Không còn việc nào. Hai bạn rảnh rồi!',
                style: theme.textTheme.bodyMedium?.copyWith(
                  color: theme.colorScheme.onSurfaceVariant,
                ),
              ),
            )
          : Column(
              children: [
                for (final t in open.take(_shown)) TaskTile(t, list: list),
                if (open.length > _shown)
                  TextButton(
                    key: const Key('tasks-widget-more'),
                    onPressed: () => context.go('/tasks'),
                    child: Text('Xem cả ${open.length} việc'),
                  ),
              ],
            ),
    );
  }
}

class BalanceWidget extends StatelessWidget {
  const BalanceWidget(this.account, {super.key});

  final Account account;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return DashboardWidget(
      key: const Key('balance-widget'),
      title: 'Tài khoản chung',
      icon: Icons.account_balance_wallet_outlined,
      route: '/overview/balance',
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: !account.linked
            ? const Text('Chưa liên kết tài khoản chung.')
            : Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    account.balance == null
                        ? 'Chưa có số dư'
                        : formatVnd(account.balance!),
                    key: const Key('balance'),
                    style: theme.textTheme.headlineMedium?.copyWith(
                      fontWeight: FontWeight.w600,
                      fontFeatures: const [FontFeature.tabularFigures()],
                    ),
                  ),
                  Text(
                    '${account.bankName} ${account.maskedNumber}',
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ),
      ),
    );
  }
}

class CycleWidget extends StatelessWidget {
  const CycleWidget(this.c, {super.key});

  final Cycle c;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return DashboardWidget(
      key: const Key('cycle-widget'),
      title: 'Kỳ ${shortDay(c.start)} – ${shortDay(c.end)}',
      icon: Icons.donut_large_outlined,
      route: '/overview/cycle',
      badge: 'Ngày ${c.day}/${c.days}',
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            LinearProgressIndicator(
              value: c.days == 0 ? 0 : (c.day / c.days).clamp(0, 1).toDouble(),
              semanticsLabel: 'Ngày ${c.day} trên ${c.days} của kỳ',
            ),
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(child: Figure('Tiền vào', c.moneyIn, incoming: true)),
                Expanded(child: Figure('Tiền ra', c.moneyOut, incoming: false)),
              ],
            ),
            if (c.unrecordedOut > 0 || c.unrecordedIn > 0)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                  'Có khoản suy ra từ số dư, bấm để xem',
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class UpcomingWidget extends StatelessWidget {
  const UpcomingWidget(this.items, {super.key});

  final List<Upcoming> items;

  static const _shown = 3;

  @override
  Widget build(BuildContext context) {
    if (items.isEmpty) return const SizedBox.shrink();
    return DashboardWidget(
      key: const Key('upcoming-widget'),
      title: 'Sắp tới',
      icon: Icons.event_outlined,
      route: '/overview/upcoming',
      badge: items.length > _shown ? '${items.length} khoản' : null,
      child: Column(
        children: [for (final u in items.take(_shown)) UpcomingTile(u)],
      ),
    );
  }
}

class RecentWidget extends StatelessWidget {
  const RecentWidget(this.items, {super.key});

  final List<Transaction> items;

  static const _shown = 4;

  @override
  Widget build(BuildContext context) {
    return DashboardWidget(
      key: const Key('recent-widget'),
      title: 'Giao dịch gần đây',
      icon: Icons.receipt_long_outlined,
      route: '/transactions',
      child: items.isEmpty
          ? const Padding(
              padding: EdgeInsets.fromLTRB(16, 4, 16, 16),
              child: Text('Chưa có giao dịch nào.'),
            )
          : Column(
              children: [
                for (final t in items.take(_shown))
                  TransactionTile(t, showDate: true),
              ],
            ),
    );
  }
}
