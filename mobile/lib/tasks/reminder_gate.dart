import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/router.dart';
import '../auth/auth_controller.dart';
import '../data/cached.dart';
import '../data/task_providers.dart';
import 'notifier.dart';

/// For messages that belong to no screen, such as the answer to "Xong" on a
/// notification.
final messengerKey = GlobalKey<ScaffoldMessengerState>();

/// Loads the tasks whenever the app is opened, which renews the scheduled
/// reminders, and carries out what the person pressed on a notification.
class ReminderGate extends ConsumerStatefulWidget {
  const ReminderGate({super.key, required this.child});

  final Widget child;

  @override
  ConsumerState<ReminderGate> createState() => _ReminderGateState();
}

class _ReminderGateState extends ConsumerState<ReminderGate>
    with WidgetsBindingObserver {
  StreamSubscription<ReminderResponse>? _sub;

  /// Pressed before the sign-in was read from the phone.
  ReminderResponse? _waiting;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    final notifier = ref.read(reminderNotifierProvider);
    _sub = notifier.responses.listen(_onResponse);
    unawaited(_start(notifier));
    ref.listenManual(authControllerProvider, (_, next) {
      if (next is SignedIn) _onSignedIn();
      if (next is SignedOut) _waiting = null;
    }, fireImmediately: true);
  }

  Future<void> _start(ReminderNotifier notifier) async {
    try {
      await notifier.start();
    } on Object catch (e) {
      debugPrint('Notifications are not available: $e');
    }
  }

  @override
  void dispose() {
    unawaited(_sub?.cancel());
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state != AppLifecycleState.resumed) return;
    // The person may come back from the phone's settings.
    ref.invalidate(reminderAccessProvider);
    if (ref.read(authControllerProvider) is SignedIn) {
      unawaited(ref.read(tasksProvider.notifier).refresh());
    }
  }

  void _onSignedIn() {
    // Reading it starts the first load.
    ref.read(tasksProvider);
    final waiting = _waiting;
    _waiting = null;
    if (waiting != null) unawaited(_carryOut(waiting));
  }

  void _onResponse(ReminderResponse response) {
    if (ref.read(authControllerProvider) is SignedIn) {
      unawaited(_carryOut(response));
    } else {
      _waiting = response;
    }
  }

  Future<void> _carryOut(ReminderResponse response) async {
    ref.read(routerProvider).go('/tasks');
    if (!response.done) return;
    final target = response.target;
    String message;
    try {
      await ref
          .read(tasksProvider.notifier)
          .complete(target.taskId, target.dueDate);
      message = 'Đã xong: ${target.title}';
    } on Object catch (e) {
      message = 'Chưa đánh dấu xong "${target.title}". ${describeError(e)}';
    }
    messengerKey.currentState?.showSnackBar(SnackBar(content: Text(message)));
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
