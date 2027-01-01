import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:soitho/api/generated/soitho_api.dart';
import 'package:soitho/app/app.dart';
import 'package:soitho/app/config.dart';
import 'package:soitho/app/providers.dart';
import 'package:soitho/auth/auth_controller.dart';
import 'package:soitho/auth/auth_interceptor.dart';
import 'package:soitho/auth/token_manager.dart';
import 'package:soitho/auth/token_store.dart';
import 'package:soitho/data/finance_providers.dart';
import 'package:soitho/data/snapshot_cache.dart';
import 'package:soitho/lock/app_lock.dart';
import 'package:soitho/shared/dates.dart';
import 'package:soitho/shared/photos.dart';
import 'package:soitho/tasks/notifier.dart';
import 'package:soitho/tasks/reminders.dart';
import 'package:soitho/tasks/repeat_rule.dart';

import 'support/fake_notifier.dart';
import 'support/fake_server.dart';
import 'support/fixtures.dart';

class _Photos implements PhotoPicker {
  @override
  Future<PickedPhoto?> pickOne(PhotoFrom from) async =>
      PickedPhoto(Uint8List.fromList([0xFF, 0xD8, 0xFF, 1]), 'ghi-chep.jpg');
  @override
  Future<List<PickedPhoto>> pickMany(int max) async => [
    PickedPhoto(Uint8List.fromList([0xFF, 0xD8, 0xFF, 2]), 'ghi-chep.jpg'),
  ];
}

class _Unlocker implements DeviceUnlocker {
  @override
  Future<bool> isAvailable() async => true;
  @override
  Future<bool> unlock() async => true;
}

Map<String, Object?> task(
  int id,
  String title, {
  int assigneeId = 0,
  String? due = '2026-12-22',
  String? time,
  String bucket = 'today',
  String? repeat,
  List<int> minutes = const [0],
  List<(String, String)> reminders = const [],
}) => {
  'id': id,
  'version': 3,
  'title': title,
  'notes': '',
  'assigneeId': assigneeId,
  'assignee': switch (assigneeId) {
    1 => 'Sói',
    2 => 'Thỏ',
    _ => '',
  },
  'dueDate': due,
  'dueTime': time,
  'important': false,
  'reminderMinutes': minutes,
  'repeat': repeat,
  'repeatText': '',
  'repeatFromCompletion': false,
  'hideFromHomeAssistant': false,
  'done': false,
  'bucket': bucket,
  'reminders': [
    for (final (at, day) in reminders) {'atUtc': at, 'dueDate': day},
  ],
  'createdBy': 'Sói',
  'updatedBy': 'Sói',
  'updatedAtUtc': '2026-12-20T01:00:00Z',
};

Map<String, Object?> listJson(
  List<Map<String, Object?>> open, {
  String channel = 'app',
  List<Map<String, Object?>> done = const [],
}) => {
  'today': '2026-12-22',
  'myId': 1,
  'members': [
    {'id': 1, 'name': 'Sói', 'reminderChannel': channel},
    {'id': 2, 'name': 'Thỏ', 'reminderChannel': 'app'},
  ],
  'open': open,
  'done': done,
  'deleted': <Object?>[],
};

void main() {
  setUpAll(() => initializeDateFormatting('vi_VN'));

  // 14:00 in Vietnam.
  final now = DateTime.utc(2026, 12, 22, 7);

  group('planned reminders', () {
    TaskList list(List<Map<String, Object?>> open, {String channel = 'app'}) =>
        TaskList.fromJson(listJson(open, channel: channel));

    test('mine and the shared ones, not past, nearest first', () {
      final plan = planReminders(
        list([
          task(
            1,
            'Đóng tiền điện',
            time: '17:00',
            reminders: [
              ('2026-12-22T10:00:00Z', '2026-12-22'),
              ('2026-12-22T06:00:00Z', '2026-12-22'),
            ],
          ),
          task(
            2,
            'Của Thỏ',
            assigneeId: 2,
            reminders: [('2026-12-22T09:00:00Z', '2026-12-22')],
          ),
          task(
            3,
            'Của Sói',
            assigneeId: 1,
            due: '2026-12-23',
            time: '09:00',
            reminders: [('2026-12-22T08:00:00Z', '2026-12-23')],
          ),
        ]),
        now,
      );
      expect(
        [for (final r in plan) r.target.title],
        ['Của Sói', 'Đóng tiền điện'],
      );
      expect(plan.first.target.body, 'Hạn 09:00 ngày mai');
      expect(plan.last.target.body, 'Hạn 17:00 hôm nay');
    });

    test('none when Home Assistant reminds me', () {
      final open = [
        task(1, 'x', reminders: [('2026-12-22T10:00:00Z', '2026-12-22')]),
      ];
      expect(planReminders(list(open, channel: 'ha'), now), isEmpty);
    });

    test('at most 50, because iOS keeps 64', () {
      final open = [
        for (var i = 0; i < 80; i++)
          task(
            i,
            'Việc $i',
            reminders: [('2026-12-23T01:00:00Z', '2026-12-23')],
          ),
      ];
      final plan = planReminders(list(open), now);
      expect(plan, hasLength(50));
      expect({for (final r in plan) r.id}, hasLength(50));
      expect(plan.every((r) => !isSnoozeId(r.id) && r.id > 0), isTrue);
    });

    test('a snoozed one stays only while its occurrence is open', () {
      const target = ReminderTarget(
        taskId: 1,
        dueDate: '2026-12-22',
        title: 'x',
        body: 'y',
      );
      expect(isSnoozeId(target.snoozeId), isTrue);
      expect(target.snoozeId, lessThan(1 << 31));
      expect(keepsSnooze(list([task(1, 'x')]), target), isTrue);
      expect(
        keepsSnooze(list([task(1, 'x', due: '2026-12-23')]), target),
        isFalse,
      );
      expect(keepsSnooze(list([]), target), isFalse);
      expect(keepsSnooze(list([task(1, 'x')], channel: 'ha'), target), isFalse);
      final back = ReminderTarget.decode(target.encode())!;
      expect((back.taskId, back.dueDate, back.title), (1, '2026-12-22', 'x'));
      expect(ReminderTarget.decode('rubbish'), isNull);
    });
  });

  group('repeat rule', () {
    String again(String rule, String due, {bool changed = false}) =>
        RepeatChoice.parse(rule)
            .toRule(parseDay(due), dueChanged: changed, fromCompletion: false);

    test('survives being edited', () {
      for (final rule in [
        'FREQ=DAILY;INTERVAL=2',
        'FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TH',
        'FREQ=MONTHLY;INTERVAL=1;BYMONTHDAY=-1',
        'FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=28,29,30;BYSETPOS=-1',
        'FREQ=MONTHLY;INTERVAL=1;BYMONTHDAY=5;UNTIL=20271231',
      ]) {
        expect(again(rule, '2026-02-28'), rule);
      }
    });

    test('a new date gives a new day of the month', () {
      expect(
        again('FREQ=MONTHLY;BYMONTHDAY=-1', '2026-12-15', changed: true),
        'FREQ=MONTHLY;INTERVAL=1;BYMONTHDAY=15',
      );
      expect(RepeatChoice.parse(null).frequency, '');
    });
  });

  test('due dates in Vietnamese', () {
    expect(dueDayLabel('2026-12-22', '2026-12-22'), 'Hôm nay');
    expect(dueDayLabel('2026-12-23', '2026-12-22'), 'Ngày mai');
    expect(dueDayLabel('2026-12-27', '2026-12-22'), 'CN 27/12');
    expect(dueDayLabel('2027-01-02', '2026-12-22'), '2/1/2027');
    expect(dueText('2026-12-31', '08:00', '2026-12-24'), '08:00 31/12');
  });

  group('screens', () {
    late FakeServer server;
    late FakeNotifier notifier;
    late MemoryTokenStore store;
    late List<Map<String, Object?>> open;
    late List<Map<String, Object?>> done;
    late String channel;
    late int addStatus;

    setUp(() {
      notifier = FakeNotifier();
      store = MemoryTokenStore()..token = 'r0';
      channel = 'app';
      addStatus = 200;
      done = [];
      open = [
        task(
          1,
          'Đóng tiền điện',
          time: '17:00',
          reminders: [('2026-12-22T10:00:00Z', '2026-12-22')],
        ),
        task(2, 'Gọi bà ngoại', assigneeId: 2, minutes: const []),
        task(
          3,
          'Đăng kiểm xe',
          assigneeId: 1,
          due: '2026-12-31',
          bucket: 'later',
        ),
      ];
      server = FakeServer((req, body) {
        Map<String, Object?> sent() => jsonDecode(body) as Map<String, Object?>;
        switch ((req.method, req.uri.path)) {
          case (_, '/oauth/token'):
            return (
              status: 200,
              body: {
                'access_token': 'a',
                'expires_in': 900,
                'refresh_token': 'r',
              },
            );
          case (_, '/api/v1/me'):
            return (
              status: 200,
              body: {
                'id': 1,
                'userName': 'soi',
                'householdId': -1,
                'isAdmin': true,
              },
            );
          case (_, '/api/v1/finance/dashboard'):
            return (status: 200, body: dashboardJson);
          case ('GET', '/api/v1/tasks'):
            return (
              status: 200,
              body: listJson(open, channel: channel, done: done),
            );
          case ('POST', '/api/v1/tasks/read-note'):
            return (
              status: 200,
              body: {
                'success': true,
                'today': '2026-12-22',
                'items': [
                  {
                    'title': 'Mua sữa',
                    'notes': '',
                    'assigneeId': 2,
                    'dueDate': '2026-12-23',
                    'dueTime': '',
                    'important': true,
                    'unsure': true,
                    'warnings': <String>[],
                    'duplicate': false,
                  },
                  {
                    'title': 'Gọi thợ điện',
                    'notes': 'sau 5 giờ',
                    'assigneeId': 0,
                    'dueDate': '',
                    'dueTime': '',
                    'important': false,
                    'unsure': false,
                    'warnings': [
                      'The date was not clear, so it was left empty',
                    ],
                    'duplicate': false,
                  },
                  {
                    'title': 'Đóng tiền điện',
                    'notes': '',
                    'assigneeId': 0,
                    'dueDate': '',
                    'dueTime': '',
                    'important': false,
                    'unsure': false,
                    'warnings': ['A task with this title is already open'],
                    'duplicate': true,
                  },
                ],
              },
            );
          case ('POST', '/api/v1/tasks/batch'):
            for (final t in sent()['tasks']! as List) {
              open.add(task(20 + open.length, (t as Map)['title']! as String));
            }
            return (
              status: 200,
              body: {'added': (sent()['tasks']! as List).length, 'failed': []},
            );
          case ('POST', '/api/v1/tasks'):
            if (addStatus != 200) return (status: addStatus, body: null);
            open.add(task(9, sent()['title']! as String, repeat: null));
            return (status: 200, body: open.last);
          case ('PUT', '/api/v1/tasks/1'):
            return (
              status: 412,
              body: {
                'errors': [
                  {
                    'code': 'somebody_changed_this_task_in_the_meantime_open_it_again_and',
                    'message': 'x',
                  },
                ],
              },
            );
          case ('PUT', '/api/v1/tasks/settings'):
            channel = sent()['reminderChannel']! as String;
            return (status: 204, body: null);
          case ('POST', '/api/v1/tasks/1/complete'):
            final t = open.firstWhere((t) => t['id'] == 1);
            open.remove(t);
            done = [
              {
                'taskId': 1,
                'title': t['title'],
                'occurrence': sent()['occurrence'],
                'completedAtUtc': '2026-12-22T07:00:00Z',
                'completedBy': 'Sói',
                'canReopen': true,
              },
            ];
            return (status: 200, body: t);
          case ('POST', '/api/v1/tasks/1/reopen'):
            done = [];
            open.insert(0, task(1, 'Đóng tiền điện', time: '17:00'));
            return (status: 200, body: open.first);
        }
        return (status: 404, body: null);
      });
    });

    Widget app() {
      final config = AppConfig(
        server: Uri.parse('https://finance.test'),
        clientId: 'soitho-android',
        redirectUri: 'vn.digifusion.soitho:/oauth/callback',
      );
      return ProviderScope(
        overrides: [
          configProvider.overrideWithValue(config),
          tokenStoreProvider.overrideWithValue(store),
          tokenManagerProvider.overrideWith(
            (ref) => TokenManager(
              config: config,
              store: store,
              http: Dio()..httpClientAdapter = server,
            ),
          ),
          dioProvider.overrideWith((ref) {
            final dio = Dio(BaseOptions(baseUrl: 'https://finance.test'))
              ..httpClientAdapter = server;
            dio.interceptors.add(
              AuthInterceptor(ref.watch(tokenManagerProvider), dio),
            );
            return dio;
          }),
          photoPickerProvider.overrideWithValue(_Photos()),
          deviceUnlockerProvider.overrideWithValue(_Unlocker()),
          deviceNamerProvider.overrideWithValue(() async => 'Test phone'),
          snapshotCacheProvider.overrideWithValue(MemorySnapshotCache()),
          reminderNotifierProvider.overrideWithValue(notifier),
          nowProvider.overrideWithValue(() => now),
        ],
        retry: (_, _) => null,
        child: const SoithoApp(),
      );
    }

    Future<void> openTasks(WidgetTester tester) async {
      await tester.pumpWidget(app());
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(NavigationDestination, 'Việc nhà'));
      await tester.pumpAndSettle();
    }

    ({RequestOptions options, String body}) sentTo(
      String method,
      String path,
    ) => server.requests.lastWhere(
      (r) => r.options.method == method && r.options.uri.path == path,
    );

    testWidgets('opening the app schedules reminders and shows today', (
      tester,
    ) async {
      await tester.pumpWidget(app());
      await tester.pumpAndSettle();
      expect(notifier.scheduled.single.target.title, 'Đóng tiền điện');
      expect(find.byKey(const Key('tasks-widget')), findsOneWidget);
      expect(find.text('Đóng tiền điện'), findsOneWidget);
      expect(
        find.text('Gọi bà ngoại'),
        findsOneWidget,
        reason: "the widget shows both spouses' tasks",
      );
    });

    testWidgets('finish and undo', (tester) async {
      await openTasks(tester);
      expect(find.text('Hôm nay (2)'), findsOneWidget);
      await tester.tap(find.byKey(const ValueKey('task-done-1')));
      await tester.pumpAndSettle();
      expect(jsonDecode(sentTo('POST', '/api/v1/tasks/1/complete').body), {
        'occurrence': '2026-12-22',
      });
      expect(find.byKey(const ValueKey('task-1')), findsNothing);
      expect(notifier.scheduled, isEmpty);
      expect(find.text('Đã xong: Đóng tiền điện'), findsOneWidget);
      await tester.tap(find.widgetWithText(SnackBarAction, 'Hoàn tác'));
      await tester.pumpAndSettle();
      expect(find.byKey(const ValueKey('task-1')), findsOneWidget);
    });

    testWidgets('filter by person', (tester) async {
      await openTasks(tester);
      await tester.tap(find.byKey(const ValueKey('task-person-2')));
      await tester.pumpAndSettle();
      expect(find.text('Gọi bà ngoại'), findsOneWidget);
      expect(find.text('Đóng tiền điện'), findsOneWidget, reason: 'shared');
      expect(find.text('Đăng kiểm xe'), findsNothing);
    });

    testWidgets('a retry of a new task keeps its key, then asks to notify', (
      tester,
    ) async {
      notifier.current = ReminderAccess.off;
      await openTasks(tester);
      await tester.tap(find.byKey(const Key('task-add')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('task-save')));
      await tester.pumpAndSettle();
      expect(find.text('Nhập việc cần làm.'), findsOneWidget);

      await tester.enterText(find.byKey(const Key('task-title')), 'Tưới cây');
      await tester.tap(find.byKey(const ValueKey('task-assignee-2')));
      await tester.ensureVisible(
        find.byKey(const ValueKey('task-repeat-WEEKLY')),
      );
      await tester.tap(find.byKey(const ValueKey('task-repeat-WEEKLY')));
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byKey(const ValueKey('task-day-SA')));
      await tester.tap(find.byKey(const ValueKey('task-day-SA')));
      addStatus = 503;
      await tester.tap(find.byKey(const Key('task-save')));
      await tester.pumpAndSettle();
      expect(notifier.asked, 0);
      final first = sentTo('POST', '/api/v1/tasks');
      addStatus = 200;
      await tester.tap(find.byKey(const Key('task-save')));
      await tester.pumpAndSettle();

      final second = sentTo('POST', '/api/v1/tasks');
      expect(
        second.options.headers['Idempotency-Key'],
        first.options.headers['Idempotency-Key'],
      );
      expect(jsonDecode(second.body), {
        'title': 'Tưới cây',
        'notes': '',
        'assigneeId': 2,
        'dueDate': '2026-12-22',
        'dueTime': '',
        'important': false,
        'reminderMinutes': [0],
        'repeat': 'FREQ=WEEKLY;INTERVAL=1;BYDAY=SA',
        'repeatFromCompletion': false,
        'hideFromHomeAssistant': false,
      });
      expect(notifier.asked, 1);
      expect(find.text('Tưới cây'), findsOneWidget);
    });

    testWidgets('a handwritten note is read, checked, then added', (
      tester,
    ) async {
      tester.view.physicalSize = const Size(1080, 4000);
      tester.view.devicePixelRatio = 3;
      addTearDown(tester.view.reset);
      await openTasks(tester);
      await tester.tap(find.byKey(const Key('task-note')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('task-note-gallery')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('task-note-read')));
      await tester.pumpAndSettle();
      expect(find.text('Chữ khó đọc, xem lại kỹ.'), findsOneWidget);
      expect(find.text('Ngày không rõ nên để trống.'), findsOneWidget);
      expect(
        find.text('Thêm 2 việc'),
        findsOneWidget,
        reason: 'duplicate is unticked',
      );
      expect(
        server.paths.where((p) => p == '/api/v1/tasks'),
        hasLength(1),
        reason: 'nothing is added before the person confirms',
      );
      await tester.enterText(
        find.descendant(
          of: find.byKey(const ValueKey('task-note-row-0')),
          matching: find.byType(TextField),
        ),
        'Mua sữa tươi',
      );
      await tester.tap(find.byKey(const Key('task-note-save')));
      await tester.pumpAndSettle();
      final batch = jsonDecode(
        sentTo('POST', '/api/v1/tasks/batch').body,
      ) as Map<String, Object?>;
      expect((batch['tasks']! as List).map((t) => (t as Map)['title']), [
        'Mua sữa tươi',
        'Gọi thợ điện',
      ]);
      expect((batch['tasks']! as List).first, containsPair('assigneeId', 2));
      expect(
        (batch['tasks']! as List).first,
        containsPair('dueDate', '2026-12-23'),
      );
      expect(batch['key'], isNotEmpty);
      expect(find.text('Mua sữa tươi'), findsOneWidget);
    });

    testWidgets('a task changed by the other person is not overwritten', (
      tester,
    ) async {
      await openTasks(tester);
      await tester.tap(find.text('Đóng tiền điện'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('task-save')));
      await tester.pumpAndSettle();
      expect(
        sentTo('PUT', '/api/v1/tasks/1').options.headers['If-Match'],
        '"3"',
      );
      expect(
        find.text('Người kia vừa sửa việc này. Mở lại rồi sửa tiếp nhé.'),
        findsOneWidget,
      );
    });

    testWidgets('choosing Home Assistant takes the reminders off the phone', (
      tester,
    ) async {
      await openTasks(tester);
      expect(notifier.scheduled, hasLength(1));
      await tester.tap(find.byKey(const Key('task-settings')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('channel-ha')));
      await tester.pumpAndSettle();
      expect(channel, 'ha');
      expect(notifier.scheduled, isEmpty);
    });

    testWidgets('"Xong" on a notification that opened the app', (tester) async {
      notifier.controller.add(
        const ReminderResponse(
          ReminderTarget(
            taskId: 1,
            dueDate: '2026-12-22',
            title: 'Đóng tiền điện',
            body: '',
          ),
          done: true,
        ),
      );
      await tester.pumpWidget(app());
      await tester.pumpAndSettle();
      expect(server.paths, contains('/api/v1/tasks/1/complete'));
      expect(find.text('Đã xong: Đóng tiền điện'), findsOneWidget);
      expect(find.byKey(const Key('task-add')), findsOneWidget);
    });

    testWidgets('signing out removes the reminders', (tester) async {
      await tester.pumpWidget(app());
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('account')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('sign-out')));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Đăng xuất'));
      await tester.pumpAndSettle();
      expect(notifier.cancelled, 1);
      expect(notifier.scheduled, isEmpty);
    });
  });
}
