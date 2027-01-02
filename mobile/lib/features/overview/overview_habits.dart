import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../api/generated/soitho_api.dart';
import '../../shared/dates.dart';
import '../../shared/money.dart';
import 'overview_widgets.dart';

/// One limit as a bar: what was spent, what is left, and a colour from 80%.
class LimitRow extends StatelessWidget {
  const LimitRow(this.limit, {super.key});

  final CategoryLimit limit;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final over = limit.level == CategoryLimitLevel.over;
    final warning = limit.level == CategoryLimitLevel.warning;
    final color = over
        ? theme.colorScheme.error
        : warning
        ? Colors.amber.shade800
        : theme.colorScheme.primary;
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(limit.name),
          Text(
            '${formatVnd(limit.spent)} / ${formatVnd(limit.limit)}',
            style: theme.textTheme.bodySmall?.copyWith(
              color: over ? theme.colorScheme.error : null,
              fontWeight: over ? FontWeight.w600 : null,
            ),
          ),
          const SizedBox(height: 4),
          LinearProgressIndicator(
            value: (limit.percent.clamp(0, 100)) / 100,
            color: color,
            minHeight: 6,
            borderRadius: BorderRadius.circular(3),
          ),
          const SizedBox(height: 2),
          Text(
            over
                ? 'Vượt ${formatVnd(limit.spent - limit.limit)}'
                : 'Còn ${formatVnd(limit.limit - limit.spent)}, khoảng ${formatVnd(limit.perDayLeft)} mỗi ngày',
            style: theme.textTheme.bodySmall?.copyWith(
              color: over
                  ? theme.colorScheme.error
                  : theme.colorScheme.onSurfaceVariant,
            ),
          ),
        ],
      ),
    );
  }
}

/// "Hạn mức chi tiêu": the fullest limits of this cycle.
class LimitsWidget extends StatelessWidget {
  const LimitsWidget(this.limits, {super.key});

  final List<CategoryLimit> limits;

  static const _shown = 3;

  @override
  Widget build(BuildContext context) {
    if (limits.isEmpty) return const SizedBox.shrink();
    final over = limits.where((l) => l.level == CategoryLimitLevel.over).length;
    final close = limits
        .where((l) => l.level == CategoryLimitLevel.warning)
        .length;
    return DashboardWidget(
      key: const Key('limits-widget'),
      title: 'Hạn mức chi tiêu',
      icon: Icons.speed_outlined,
      route: '/overview/meeting',
      badge: over > 0
          ? '$over vượt hạn mức'
          : close > 0
          ? '$close sắp hết'
          : null,
      child: Padding(
        padding: const EdgeInsets.only(bottom: 8),
        child: Column(
          children: [for (final l in limits.take(_shown)) LimitRow(l)],
        ),
      ),
    );
  }
}

/// "Đến kỳ lương tới": what can be spent each day until the next payday.
class ForecastWidget extends StatelessWidget {
  const ForecastWidget(this.forecast, {super.key});

  final Forecast? forecast;

  @override
  Widget build(BuildContext context) {
    final f = forecast;
    if (f == null) return const SizedBox.shrink();
    final theme = Theme.of(context);
    final short = f.level == ForecastLevel.short;
    final tight = f.level == ForecastLevel.tight;
    return DashboardWidget(
      key: const Key('forecast-widget'),
      title:
          'Đến kỳ lương tới (${shortDay(f.payday)}, còn ${f.daysUntil} ngày)',
      icon: Icons.hourglass_bottom,
      route: '/overview/cycle',
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (short)
              Text(
                'Số dư không đủ cho các khoản phải trả',
                style: theme.textTheme.titleMedium?.copyWith(
                  color: theme.colorScheme.error,
                ),
              )
            else
              Text(
                '${formatVnd(f.safePerDay)} mỗi ngày',
                style: theme.textTheme.titleLarge,
              ),
            if (tight)
              Text(
                'Với tốc độ chi hiện tại, tiền sẽ hết trước ngày lương.',
                style: theme.textTheme.bodySmall?.copyWith(
                  color: Colors.amber.shade900,
                ),
              ),
            const SizedBox(height: 4),
            Text(
              'Còn được chi ${formatVnd(f.available)} sau khi trừ ${formatVnd(f.fixedOut)} nợ đến hạn. Chỉ là ước tính.',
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

/// "Trả nợ": what is left of each debt and when it will be paid off.
class DebtsWidget extends StatelessWidget {
  const DebtsWidget(this.debts, {required this.withoutBalance, super.key});

  final List<DebtStatus> debts;
  final int withoutBalance;

  @override
  Widget build(BuildContext context) {
    if (debts.isEmpty && withoutBalance == 0) return const SizedBox.shrink();
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodySmall?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    return DashboardWidget(
      key: const Key('debts-widget'),
      title: 'Tiến độ trả nợ',
      icon: Icons.account_balance_outlined,
      route: '/overview/cycle',
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            for (final d in debts)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(d.name, style: theme.textTheme.titleSmall),
                    Text(
                      formatVnd(d.balance),
                      style: theme.textTheme.titleMedium,
                    ),
                    if (d.level == DebtStatusLevel.done)
                      Text('Đã trả hết', style: muted)
                    else if (d.level == DebtStatusLevel.never)
                      Text(
                        'Số trả mỗi tháng chưa đủ trả lãi, khoản nợ này sẽ không hết.',
                        style: muted?.copyWith(color: theme.colorScheme.error),
                      )
                    else if (d.monthsLeft != null && d.payoffDate != null)
                      Text(
                        'Trả hết sau ${d.monthsLeft} kỳ, khoảng ${_monthOf(d.payoffDate!)}'
                        '${d.interestLeft > 0 ? ', còn ~${formatVnd(d.interestLeft)} tiền lãi' : ''}',
                        style: muted,
                      ),
                  ],
                ),
              ),
            if (withoutBalance > 0)
              Text(
                'Nhập dư nợ (và lãi suất) trong Cài đặt trên web để xem khi nào trả hết.',
                style: muted,
              ),
            if (debts.isNotEmpty)
              Text('Ước tính, coi như mỗi kỳ đều trả đúng ngày.', style: muted),
          ],
        ),
      ),
    );
  }

  static String _monthOf(String isoDate) =>
      '${isoDate.substring(5, 7)}/${isoDate.substring(0, 4)}';
}

/// Entry points to the two money habits: asking before spending, and the
/// monthly money meeting.
class HabitsWidget extends StatelessWidget {
  const HabitsWidget({super.key, required this.waiting});

  final int waiting;

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Column(
        children: [
          ListTile(
            key: const Key('open-spend'),
            leading: const Icon(Icons.thumb_up_alt_outlined),
            title: const Text('Xin đồng thuận trước khi chi'),
            trailing: waiting > 0
                ? Badge(label: Text('$waiting chờ bạn'))
                : const Icon(Icons.chevron_right),
            onTap: () => context.go('/overview/spend'),
          ),
          const Divider(height: 1),
          ListTile(
            key: const Key('open-meeting'),
            leading: const Icon(Icons.forum_outlined),
            title: const Text('Họp tiền hằng tháng'),
            trailing: const Icon(Icons.chevron_right),
            onTap: () => context.go('/overview/meeting'),
          ),
        ],
      ),
    );
  }
}
