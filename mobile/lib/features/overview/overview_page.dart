import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/finance_providers.dart';
import '../../shared/widgets.dart';
import '../home/sync_button.dart';
import 'overview_habits.dart';
import 'overview_widgets.dart';

class OverviewPage extends ConsumerWidget {
  const OverviewPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(dashboardProvider);
    final now = ref.watch(nowProvider)();
    return Scaffold(
      appBar: AppBar(
        title: const Text('Tổng quan'),
        actions: [
          const SyncButton(),
          IconButton(
            key: const Key('account'),
            tooltip: 'Tài khoản',
            onPressed: () => context.go('/overview/account'),
            icon: const Icon(Icons.account_circle_outlined),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: ref.read(dashboardProvider.notifier).refresh,
        child: switch (async) {
          AsyncValue(:final value?) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              if (value.offline) OfflineNote(savedAt: value.savedAt, now: now),
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
                child: _Dashboard(value.value),
              ),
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

class _Dashboard extends StatelessWidget {
  const _Dashboard(this.d);

  final Dashboard d;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        BalanceWidget(d.account),
        const TasksWidget(),
        CycleWidget(d.cycle),
        ForecastWidget(d.forecast),
        UpcomingWidget(d.upcoming),
        LimitsWidget(d.limits ?? const []),
        DebtsWidget(
          d.debts ?? const [],
          withoutBalance: d.debtsWithoutBalance ?? 0,
        ),
        HabitsWidget(waiting: d.spendRequestsWaiting ?? 0),
        RecentWidget(d.recent),
      ],
    );
  }
}
