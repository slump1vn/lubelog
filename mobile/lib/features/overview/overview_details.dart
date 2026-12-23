import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/finance_providers.dart';
import '../../shared/widgets.dart';
import 'overview_cards.dart';

/// A page that shows one part of the dashboard in full.
class _DetailPage extends ConsumerWidget {
  const _DetailPage({required this.title, required this.builder});

  final String title;
  final Widget Function(Dashboard d, DateTime now) builder;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(dashboardProvider);
    final now = ref.watch(nowProvider)();
    return Scaffold(
      appBar: AppBar(title: Text(title)),
      body: RefreshIndicator(
        onRefresh: ref.read(dashboardProvider.notifier).refresh,
        child: switch (async) {
          AsyncValue(:final value?) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
            children: [
              if (value.offline) OfflineNote(savedAt: value.savedAt, now: now),
              builder(value.value, now),
            ],
          ),
          AsyncValue(:final error?) => MessageView.error(
            error,
            onRetry: () => ref.invalidate(dashboardProvider),
          ),
          _ => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }
}

class BalanceDetailPage extends StatelessWidget {
  const BalanceDetailPage({super.key});

  @override
  Widget build(BuildContext context) => _DetailPage(
    title: 'Tài khoản chung',
    builder: (d, now) =>
        BalanceCard(d.account, history: d.balanceHistory, now: now),
  );
}

class CycleDetailPage extends StatelessWidget {
  const CycleDetailPage({super.key});

  @override
  Widget build(BuildContext context) =>
      _DetailPage(title: 'Kỳ hiện tại', builder: (d, _) => CycleCard(d.cycle));
}

class UpcomingDetailPage extends StatelessWidget {
  const UpcomingDetailPage({super.key});

  @override
  Widget build(BuildContext context) => _DetailPage(
    title: 'Sắp tới',
    builder: (d, _) => d.upcoming.isEmpty
        ? const Card(
            child: Padding(
              padding: EdgeInsets.all(16),
              child: Text('Không có khoản nào sắp tới.'),
            ),
          )
        : Card(
            child: Column(
              children: [for (final u in d.upcoming) UpcomingTile(u)],
            ),
          ),
  );
}
