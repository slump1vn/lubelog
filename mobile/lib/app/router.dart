import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../auth/auth_controller.dart';
import '../features/home/home_shell.dart';
import '../features/home/account_page.dart';
import '../features/budget/budget_edit_page.dart';
import '../features/budget/budget_page.dart';
import '../features/food/food_members_page.dart';
import '../features/food/food_page.dart';
import '../features/health/health_page.dart';
import '../features/receipt/receipt_page.dart';
import '../features/reconciliation/reconciliation_page.dart';
import '../features/tasks/tasks_page.dart';
import '../features/sessions/sessions_page.dart';
import '../features/habits/money_meeting_page.dart';
import '../features/habits/spend_requests_page.dart';
import '../features/overview/overview_details.dart';
import '../features/overview/overview_page.dart';
import '../features/transactions/transactions_page.dart';
import '../features/login/login_page.dart';

/// Lets go_router re-run its redirect when the sign-in changes.
class _AuthListenable extends ChangeNotifier {
  void notify() => notifyListeners();
}

final routerProvider = Provider<GoRouter>((ref) {
  final listenable = _AuthListenable();
  ref.listen(authControllerProvider, (_, _) => listenable.notify());
  final router = GoRouter(
    initialLocation: '/overview',
    refreshListenable: listenable,
    redirect: (context, state) {
      final auth = ref.read(authControllerProvider);
      final atLogin = state.matchedLocation == '/login';
      final atSplash = state.matchedLocation == '/splash';
      return switch (auth) {
        AuthChecking() => atSplash ? null : '/splash',
        SignedOut() => atLogin ? null : '/login',
        SignedIn() => (atLogin || atSplash) ? '/overview' : null,
      };
    },
    routes: [
      GoRoute(path: '/splash', builder: (_, _) => const _Splash()),
      GoRoute(path: '/login', builder: (_, _) => const LoginPage()),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => HomeShell(shell: shell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: '/overview',
                builder: (_, _) => const OverviewPage(),
                routes: [
                  GoRoute(
                    path: 'balance',
                    builder: (_, _) => const BalanceDetailPage(),
                  ),
                  GoRoute(
                    path: 'cycle',
                    builder: (_, _) => const CycleDetailPage(),
                  ),
                  GoRoute(
                    path: 'upcoming',
                    builder: (_, _) => const UpcomingDetailPage(),
                  ),
                  GoRoute(
                    path: 'spend',
                    builder: (_, _) => const SpendRequestsPage(),
                  ),
                  GoRoute(
                    path: 'meeting',
                    builder: (_, _) => const MoneyMeetingPage(),
                  ),
                  GoRoute(
                    path: 'account',
                    builder: (_, _) => const AccountPage(),
                    routes: [
                      GoRoute(
                        path: 'sessions',
                        builder: (_, _) => const SessionsPage(),
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: '/transactions',
                builder: (_, _) => const TransactionsPage(),
                routes: [
                  GoRoute(
                    path: 'reconciliation',
                    builder: (_, _) => const ReconciliationPage(),
                    routes: [
                      GoRoute(
                        path: 'receipt',
                        builder: (_, _) => const ReceiptPage(),
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: '/budget',
                builder: (_, _) => const BudgetPage(),
                routes: [
                  GoRoute(
                    path: 'edit',
                    builder: (_, _) => const BudgetEditPage(),
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: '/health',
                builder: (_, _) => const HealthPage(),
                routes: [
                  GoRoute(
                    path: 'food',
                    builder: (_, _) => const FoodPage(),
                    routes: [
                      GoRoute(
                        path: 'history',
                        builder: (_, _) => const FoodHistoryPage(),
                      ),
                    ],
                  ),
                  GoRoute(
                    path: 'members',
                    builder: (_, _) => const FoodMembersPage(),
                  ),
                  GoRoute(
                    path: 'member/:id',
                    builder: (_, state) => MemberHistoryPage(
                      memberId: state.pathParameters['id']!,
                    ),
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(path: '/tasks', builder: (_, _) => const TasksPage()),
            ],
          ),
        ],
      ),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    listenable.dispose();
  });
  return router;
});

class _Splash extends StatelessWidget {
  const _Splash();

  @override
  Widget build(BuildContext context) =>
      const Scaffold(body: Center(child: CircularProgressIndicator()));
}
