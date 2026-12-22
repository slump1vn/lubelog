import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:timezone/timezone.dart' as tz;

import '../api/generated/soitho_api.dart';
import 'reminders.dart';

/// Whether the phone lets this app remind.
enum ReminderAccess {
  /// Notifications are turned off for the app.
  off,

  /// Allowed, but Android may deliver them some minutes late.
  inexact,

  /// Allowed at the exact time.
  exact,
}

/// What the person did with a notification.
class ReminderResponse {
  const ReminderResponse(this.target, {required this.done});

  final ReminderTarget target;

  /// True for the "Xong" button, false for a tap on the notification.
  final bool done;
}

/// The phone's own notifications, scheduled ahead so they also come without
/// a connection and after a restart.
abstract class ReminderNotifier {
  /// Taps and "Xong" while the app runs, and the one that opened it.
  Stream<ReminderResponse> get responses;

  Future<void> start();

  Future<ReminderAccess> access();

  /// Asks the person; call it from something they pressed.
  Future<ReminderAccess> requestAccess();

  /// Makes the scheduled notifications match the list.
  Future<void> sync(TaskList list, DateTime now);

  /// Nothing about the household stays scheduled or on screen.
  Future<void> cancelAll();
}

const _doneAction = 'done';
const _snoozeAction = 'snooze';
const _category = 'task';

InitializationSettings _settings() => InitializationSettings(
  android: const AndroidInitializationSettings('ic_stat_task'),
  iOS: DarwinInitializationSettings(
    // Asked later, when the person turns reminders on.
    requestAlertPermission: false,
    requestBadgePermission: false,
    requestSoundPermission: false,
    notificationCategories: [
      DarwinNotificationCategory(
        _category,
        actions: [
          // Opens the app: it holds the sign-in, and only one place may
          // refresh its token at a time.
          DarwinNotificationAction.plain(
            _doneAction,
            'Xong',
            options: {DarwinNotificationActionOption.foreground},
          ),
          DarwinNotificationAction.plain(_snoozeAction, 'Nhắc lại sau 1 giờ'),
        ],
      ),
    ],
  ),
);

const _details = NotificationDetails(
  android: AndroidNotificationDetails(
    'tasks',
    'Nhắc việc',
    channelDescription: 'Nhắc các việc cần làm của hai vợ chồng',
    importance: Importance.high,
    priority: Priority.high,
    category: AndroidNotificationCategory.reminder,
    actions: [
      AndroidNotificationAction(_doneAction, 'Xong', showsUserInterface: true),
      AndroidNotificationAction(_snoozeAction, 'Nhắc lại sau 1 giờ'),
    ],
  ),
  iOS: DarwinNotificationDetails(categoryIdentifier: _category),
);

/// "Nhắc lại sau 1 giờ" runs without opening the app, in its own isolate.
@pragma('vm:entry-point')
Future<void> onBackgroundReminderAction(NotificationResponse response) async {
  if (response.actionId != _snoozeAction) return;
  WidgetsFlutterBinding.ensureInitialized();
  final plugin = FlutterLocalNotificationsPlugin();
  await plugin.initialize(settings: _settings());
  await _snooze(plugin, ReminderTarget.decode(response.payload));
}

Future<void> _snooze(
  FlutterLocalNotificationsPlugin plugin,
  ReminderTarget? target,
) async {
  if (target == null) return;
  await _schedule(
    plugin,
    id: target.snoozeId,
    target: target,
    at: DateTime.now().toUtc().add(snoozeDelay),
    exact: await _canBeExact(plugin),
  );
}

Future<bool> _canBeExact(FlutterLocalNotificationsPlugin plugin) async {
  if (defaultTargetPlatform != TargetPlatform.android) return true;
  return await plugin
          .resolvePlatformSpecificImplementation<
            AndroidFlutterLocalNotificationsPlugin
          >()
          ?.canScheduleExactNotifications() ??
      false;
}

Future<void> _schedule(
  FlutterLocalNotificationsPlugin plugin, {
  required int id,
  required ReminderTarget target,
  required DateTime at,
  required bool exact,
}) => plugin.zonedSchedule(
  id: id,
  title: target.title,
  body: target.body,
  payload: target.encode(),
  // A moment, not a wall-clock time: the same in every time zone.
  scheduledDate: tz.TZDateTime.from(at, tz.UTC),
  notificationDetails: _details,
  androidScheduleMode: exact
      ? AndroidScheduleMode.exactAllowWhileIdle
      : AndroidScheduleMode.inexactAllowWhileIdle,
);

class LocalReminderNotifier implements ReminderNotifier {
  final _plugin = FlutterLocalNotificationsPlugin();
  // Not broadcast: the tap that opened the app waits for its listener.
  final _responses = StreamController<ReminderResponse>();
  Future<void>? _started;
  Future<void> _last = Future.value();

  @override
  Stream<ReminderResponse> get responses => _responses.stream;

  @override
  Future<void> start() => _started ??= _start();

  Future<void> _start() async {
    await _plugin.initialize(
      settings: _settings(),
      onDidReceiveNotificationResponse: _onResponse,
      onDidReceiveBackgroundNotificationResponse: onBackgroundReminderAction,
    );
    final launch = await _plugin.getNotificationAppLaunchDetails();
    final response = launch?.notificationResponse;
    if ((launch?.didNotificationLaunchApp ?? false) && response != null) {
      _onResponse(response);
    }
  }

  void _onResponse(NotificationResponse response) {
    final target = ReminderTarget.decode(response.payload);
    if (target == null) return;
    if (response.actionId == _snoozeAction) {
      unawaited(_snooze(_plugin, target));
      return;
    }
    _responses.add(
      ReminderResponse(target, done: response.actionId == _doneAction),
    );
  }

  AndroidFlutterLocalNotificationsPlugin? get _android => _plugin
      .resolvePlatformSpecificImplementation<
        AndroidFlutterLocalNotificationsPlugin
      >();

  IOSFlutterLocalNotificationsPlugin? get _ios => _plugin
      .resolvePlatformSpecificImplementation<
        IOSFlutterLocalNotificationsPlugin
      >();

  @override
  Future<ReminderAccess> access() async {
    await start();
    if (defaultTargetPlatform == TargetPlatform.android) {
      if (!(await _android?.areNotificationsEnabled() ?? false)) {
        return ReminderAccess.off;
      }
      return await _canBeExact(_plugin)
          ? ReminderAccess.exact
          : ReminderAccess.inexact;
    }
    final options = await _ios?.checkPermissions();
    return (options?.isEnabled ?? false)
        ? ReminderAccess.exact
        : ReminderAccess.off;
  }

  @override
  Future<ReminderAccess> requestAccess() async {
    await start();
    if (defaultTargetPlatform == TargetPlatform.android) {
      final allowed = await _android?.requestNotificationsPermission() ?? false;
      if (allowed && !await _canBeExact(_plugin)) {
        await _android?.requestExactAlarmsPermission();
      }
    } else {
      await _ios?.requestPermissions(alert: true, badge: true, sound: true);
    }
    return access();
  }

  @override
  Future<void> sync(TaskList list, DateTime now) =>
      _inOrder(() => _sync(list, now));

  /// One change at a time: two refreshes at once must not mix their lists.
  Future<void> _inOrder(Future<void> Function() change) {
    final result = _last.then((_) => change());
    _last = result.then((_) {}, onError: (Object _) {});
    return result;
  }

  Future<void> _sync(TaskList list, DateTime now) async {
    await start();
    final plan = {for (final r in planReminders(list, now)) r.id: r};
    for (final pending in await _plugin.pendingNotificationRequests()) {
      final target = ReminderTarget.decode(pending.payload);
      final keep = isSnoozeId(pending.id)
          ? target != null && keepsSnooze(list, target)
          : plan.containsKey(pending.id);
      if (!keep) await _plugin.cancel(id: pending.id);
    }
    final exact = await _canBeExact(_plugin);
    for (final r in plan.values) {
      await _schedule(
        _plugin,
        id: r.id,
        target: r.target,
        at: r.at,
        exact: exact,
      );
    }
  }

  @override
  Future<void> cancelAll() => _inOrder(() async {
    await start();
    await _plugin.cancelAll();
  });
}

final reminderNotifierProvider = Provider<ReminderNotifier>(
  (ref) => LocalReminderNotifier(),
);

final reminderAccessProvider = FutureProvider<ReminderAccess>(
  (ref) => ref.read(reminderNotifierProvider).access(),
);
