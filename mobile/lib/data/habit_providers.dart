import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/generated/soitho_api.dart';
import '../app/providers.dart';
import 'finance_providers.dart';

/// Summary of the last finished budget cycle, with the couple's notes.
final moneyMeetingProvider = FutureProvider.autoDispose<MoneyMeeting>(
  (ref) => ref.watch(apiProvider).getMoneyMeeting(),
);

/// Requests to spend from a shared fund, newest first.
final spendRequestsProvider = FutureProvider.autoDispose<SpendRequestList>(
  (ref) => ref.watch(apiProvider).getSpendRequests(),
);

/// Writes of the money habits: they refresh what the screens show.
class HabitWrites {
  HabitWrites(this._ref);
  final Ref _ref;

  ApiClient get _api => _ref.read(apiProvider);

  Future<void> saveNotes(String text) async {
    await _api.saveMoneyMeetingNotes(body: MoneyMeetingNoteInput(text: text));
    _ref.invalidate(moneyMeetingProvider);
  }

  Future<void> ask({
    required int amount,
    required String fundKey,
    required String purpose,
  }) async {
    await _api.askToSpend(
      body: SpendRequestInput(
        amount: amount,
        fundKey: fundKey,
        purpose: purpose,
      ),
    );
    _ref.invalidate(spendRequestsProvider);
    await _ref.read(dashboardProvider.notifier).refresh();
  }

  Future<void> answer(String id, {required bool approve}) async {
    await _api.answerSpendRequest(
      id: id,
      body: SpendAnswer(approve: approve),
    );
    _ref.invalidate(spendRequestsProvider);
    await _ref.read(dashboardProvider.notifier).refresh();
  }
}

final habitWritesProvider = Provider<HabitWrites>(HabitWrites.new);
