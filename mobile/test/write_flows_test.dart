import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:soitho/app/app.dart';
import 'package:soitho/app/config.dart';
import 'package:soitho/app/providers.dart';
import 'package:soitho/auth/auth_controller.dart';
import 'package:soitho/auth/auth_interceptor.dart';
import 'package:soitho/auth/authorizer.dart';
import 'package:soitho/auth/token_manager.dart';
import 'package:soitho/auth/token_store.dart';
import 'package:soitho/data/finance_providers.dart';
import 'package:soitho/data/snapshot_cache.dart';
import 'package:soitho/data/write_api.dart';
import 'package:soitho/lock/app_lock.dart';
import 'package:soitho/shared/issues.dart';
import 'package:soitho/shared/photos.dart';

import 'support/fake_server.dart';
import 'support/fixtures.dart';

class _Authorizer implements Authorizer {
  @override
  Future<AuthorizationGrant?> authorize() async =>
      (code: 'code-1', codeVerifier: 'v' * 43);
}

class _Unlocker implements DeviceUnlocker {
  @override
  Future<bool> isAvailable() async => true;
  @override
  Future<bool> unlock() async => true;
}

class _Photos implements PhotoPicker {
  @override
  Future<PickedPhoto?> pickOne(PhotoFrom from) async =>
      PickedPhoto(Uint8List.fromList([0xFF, 0xD8, 0xFF, 1]), 'hoa-don.jpg');
  @override
  Future<List<PickedPhoto>> pickMany(int max) async => [
    PickedPhoto(Uint8List.fromList([0xFF, 0xD8, 0xFF, 2]), 'nhan.jpg'),
  ];
}

Map<String, Object?> gap(String key, {int amount = 300000}) => {
  'key': key,
  'fromUtc': '2026-11-19T02:00:00Z',
  'toUtc': '2026-11-20T05:00:00Z',
  'balanceBefore': 12900000,
  'balanceAfter': 12600000,
  'amount': amount,
  'direction': 'out',
  'manualEntries': 0,
};

Map<String, Object?> health(double weight) => {
  'referenceVersion': '2026-12-01',
  'members': [
    {
      'member': {
        'id': 'h1',
        'name': 'Chồng',
        'sex': 'Male',
        'birthYear': 1983,
        'heightCm': 174,
        'weightKg': weight,
        'activity': 'Light',
        'waistCm': null,
      },
      'lastMeasuredDate': '2026-11-30',
      'bmi': 23.9,
      'bmiClass': 'overweight',
      'healthyWeightMinKg': 56.1,
      'healthyWeightMaxKg': 69.3,
      'change30DaysKg': -0.6,
      'waistHighRisk': false,
      'energyNeedKcal': 2480,
      'points': [
        {'date': '2026-10-31', 'weightKg': 73},
        {'date': '2026-11-30', 'weightKg': weight},
      ],
      'notes': [
        {
          'level': 'Info',
          'textVi': 'BMI 23,9: thừa cân theo ngưỡng cho người châu Á.',
          'textEn': '',
          'sourceName': 'WHO',
          'sourceUrl': 'https://pubmed.ncbi.nlm.nih.gov/14726171/',
        },
      ],
    },
  ],
};

Map<String, Object?> manual(int id, {String category = 'Chung: Ăn uống'}) => {
  ...tx(id, amount: 300000),
  'source': 'manual',
  'category': category,
  'note': 'Đi chợ',
};

void main() {
  late FakeServer server;
  late MemoryTokenStore store;
  late List<Map<String, Object?>> gaps;
  late List<Map<String, Object?>> manuals;
  late Map<String, Object?> budget;
  late String etag;
  late List<Map<String, Object?>> spendRequests;
  late List<String> meetingNotes;

  setUp(() {
    store = MemoryTokenStore()..token = 'r0';
    gaps = [gap('g1')];
    manuals = [];
    budget = jsonDecode(jsonEncode(budgetJson)) as Map<String, Object?>;
    etag = '"v1"';
    spendRequests = [
      {
        'id': 'r1',
        'requesterUserId': 2,
        'requesterName': 'Thỏ',
        'amount': 2500000,
        'purpose': 'Sửa máy giặt',
        'fundKey': 'shared',
        'fundName': 'Chi tiêu chung',
        'createdAtUtc': '2026-11-20T03:00:00Z',
        'status': 'pending',
        'answeredByName': '',
        'canAnswer': true,
      },
    ];
    meetingNotes = [];
    server = FakeServer((req, body) {
      final path = req.uri.path;
      switch ((req.method, path)) {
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
        case (_, '/api/v1/finance/transactions'):
          return (
            status: 200,
            body: {
              'items': [tx(3)],
              'nextCursor': null,
            },
          );
        case ('GET', '/api/v1/finance/budget'):
          return (status: 200, body: budget);
        case ('PUT', '/api/v1/finance/budget'):
          if (req.headers['If-Match'] != etag) {
            return (status: 412, body: {'title': 'Changed by someone else'});
          }
          final sent = jsonDecode(body) as Map<String, Object?>;
          if ((sent['approvalThreshold']! as int) <= 0) {
            return (
              status: 422,
              body: {
                'title': 'Invalid budget',
                'errors': [
                  {
                    'code': 'approval_threshold_must_be_greater_than_0',
                    'message': 'Approval threshold must be greater than 0',
                    'args': <String>[],
                  },
                ],
              },
            );
          }
          budget = sent;
          etag = '"v2"';
          return (status: 200, body: budget);
        case ('GET', '/api/v1/finance/reconciliation'):
          return (
            status: 200,
            body: {
              'hasAccount': true,
              'gaps': gaps,
              'manualEntries': manuals,
              'categories': ['Chung: Ăn uống', 'Other'],
            },
          );
        case ('POST', '/api/v1/finance/manual-transactions'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          if (!gaps.any((g) => g['key'] == sent['gapKey'])) {
            // Already explained: the same key gets its entry back.
            return manuals.isNotEmpty
                ? (status: 200, body: manuals.first)
                : (
                    status: 409,
                    body: {
                      'errors': [
                        {
                          'code': 'gap_not_found',
                          'message': 'x',
                          'args': <String>[],
                        },
                      ],
                    },
                  );
          }
          gaps.removeWhere((g) => g['key'] == sent['gapKey']);
          manuals.add(manual(40, category: sent['category']! as String));
          return (status: 201, body: manuals.last);
        case ('DELETE', '/api/v1/finance/manual-transactions/40'):
          manuals.clear();
          gaps.add(gap('g1'));
          return (status: 204, body: null);
        case ('POST', '/api/v1/finance/account/sync'):
          return (
            status: 200,
            body: {
              'succeeded': true,
              'added': 2,
              'error': null,
              'lastRunUtc': '2026-11-21T06:00:00Z',
              'recent': false,
            },
          );
        case ('POST', '/api/v1/finance/receipts/read'):
          return (
            status: 200,
            body: {
              'kind': 'receipt',
              'vendor': 'Bách Hóa Xanh',
              'date': '2026-11-20',
              'total': 250000,
              'content': 'rau, thịt',
              'reference': '',
              'gaps': [gap('g1')],
              'alreadyRecorded': null,
            },
          );
        case ('GET', '/api/v1/me/sessions'):
          return (
            status: 200,
            body: [
              {
                'id': 7,
                'kind': 'app',
                'deviceName': 'Test phone',
                'createdUtc': '2026-11-21T01:00:00Z',
                'lastSeenUtc': '2026-11-21T06:00:00Z',
                'expiresUtc': '2026-12-21T01:00:00Z',
                'isCurrent': true,
              },
              {
                'id': 8,
                'kind': 'browser',
                'deviceName': 'Chrome trên Windows',
                'createdUtc': '2026-11-20T01:00:00Z',
                'lastSeenUtc': '2026-11-20T06:00:00Z',
                'expiresUtc': '2026-12-20T01:00:00Z',
                'isCurrent': false,
              },
            ],
          );
        case ('POST', '/api/v1/food/read'):
          return (
            status: 200,
            body: {
              'success': true,
              'message': '',
              'reading': {
                'productName': 'チョコクッキー',
                'language': 'ja',
                'productNameVi': 'Bánh quy sô-cô-la',
                'ingredientsVi': 'Bột mì, đường, E322',
                'descriptionVi': 'Bảo quản nơi khô mát.',
                'onlineName': 'Choco Cookie (Meiji)',
                'onlineUrl':
                    'https://world.openfoodfacts.org/product/4902777000000',
                'kind': 'Food',
                'basis': 'Per100',
                'fat': 22,
                'sugars': 30,
                'salt': 0.9,
                'ingredients': 'bột mì, đường, E322',
                'uncertain': ['salt'],
              },
            },
          );
        case ('POST', '/api/v1/food/analyze'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          return (
            status: 200,
            body: {
              'success': true,
              'message': '',
              'scanId': 5,
              'reading': sent['reading'],
              'analysis': {
                'hasNutrition': true,
                'ratings': [
                  {
                    'nutrient': 'sugars',
                    'per100': 30,
                    'light': 'Red',
                    'redByPortion': false,
                    'dailyLimit': 50,
                  },
                ],
                'additives': [
                  {
                    'code': 'E322',
                    'nameVi': 'Lecithin',
                    'known': true,
                    'notes': <Object?>[],
                  },
                ],
                'allergens': [
                  {
                    'group': 'gluten',
                    'matched': 'bột mì',
                    'mayContain': false,
                    'inProfile': false,
                  },
                ],
                'flags': <Object?>[],
                'issues': <Object?>[],
                'personal': [
                  {
                    'name': 'Chồng',
                    'bmi': 23.8,
                    'bmiClass': 'overweight',
                    'energyNeedKcal': 2540,
                    'ageAssumed': true,
                    'portionSize': 100,
                    'portionIs100': true,
                    'shares': [
                      {
                        'nutrient': 'sugars',
                        'amount': 30,
                        'dailyLimit': 64,
                        'percent': 47,
                      },
                    ],
                    'maxPortionsPerDay': 2.1,
                    'notes': [
                      {
                        'level': 'Caution',
                        'textVi': 'Thực phẩm giàu năng lượng.',
                        'textEn': 'Energy-dense.',
                        'sourceName': 'WCRF',
                        'sourceUrl': 'https://www.wcrf.org',
                      },
                    ],
                  },
                ],
                'redCount': 1,
                'amberCount': 0,
                'greenCount': 0,
              },
            },
          );
        case ('GET', '/api/v1/finance/spend-requests'):
          return (
            status: 200,
            body: {
              'approvalThreshold': 1000000,
              'funds': [
                {'key': 'shared', 'name': 'Chi tiêu chung'},
              ],
              'requests': spendRequests,
            },
          );
        case ('POST', '/api/v1/finance/spend-requests'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          if ((sent['amount']! as int) <= 0) {
            return (
              status: 422,
              body: {
                'errors': [
                  {
                    'code': 'enter_an_amount_above_zero',
                    'message': 'Enter an amount above zero',
                    'args': <String>[],
                  },
                ],
              },
            );
          }
          final created = {
            'id': 'r2',
            'requesterUserId': 1,
            'requesterName': 'Sói',
            'amount': sent['amount'],
            'purpose': sent['purpose'],
            'fundKey': sent['fundKey'],
            'fundName': 'Chi tiêu chung',
            'createdAtUtc': '2026-11-21T07:00:00Z',
            'status': 'pending',
            'answeredByName': '',
            'canAnswer': false,
          };
          spendRequests.insert(0, created);
          return (status: 201, body: created);
        case ('POST', '/api/v1/finance/spend-requests/r1/answer'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          spendRequests[0] = {
            ...spendRequests[0],
            'status': sent['approve']! as bool ? 'approved' : 'declined',
            'answeredByUserId': 1,
            'answeredByName': 'Sói',
            'canAnswer': false,
          };
          return (status: 200, body: spendRequests[0]);
        case ('GET', '/api/v1/finance/money-meeting'):
          return (
            status: 200,
            body: {
              'cycleStart': '2026-10-05',
              'cycleEnd': '2026-11-04',
              'moneyIn': 25000000,
              'moneyOut': 21000000,
              'net': 4000000,
              'unrecordedOut': 0,
              'uncategorizedOut': 120000,
              'limits': (dashboardJson['limits']! as List<Object?>),
              if (meetingNotes.isNotEmpty)
                'notes': {
                  'userId': 1,
                  'userName': 'Sói',
                  'savedAtUtc': '2026-11-05T13:00:00Z',
                  'text': meetingNotes.last,
                },
            },
          );
        case ('POST', '/api/v1/finance/money-meeting/notes'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          meetingNotes.add(sent['text']! as String);
          return (
            status: 200,
            body: {
              'cycleStart': '2026-10-05',
              'cycleEnd': '2026-11-04',
              'moneyIn': 1,
              'moneyOut': 1,
              'net': 0,
              'unrecordedOut': 0,
              'uncategorizedOut': 0,
              'limits': <Object?>[],
            },
          );
        case ('DELETE', '/api/v1/me/sessions/8'):
          return (status: 204, body: null);
        case ('GET', '/api/v1/food/members'):
          return (
            status: 200,
            body: {'id': -1, 'members': <Object?>[], 'updatedBy': ''},
          );
        case ('GET', '/api/v1/health'):
          return (status: 200, body: health(72.4));
        case ('POST', '/api/v1/health/measurements'):
          final sent = jsonDecode(body) as Map<String, Object?>;
          return (
            status: 200,
            body: health((sent['weightKg']! as num).toDouble()),
          );
        case ('PUT', '/api/v1/food/members'):
          return (
            status: 200,
            body: {'success': true, 'message': 'Health details saved'},
          );
      }
      return (status: 404, body: null);
    });
    server.headers = (req) => req.uri.path == '/api/v1/finance/budget'
        ? {
            'etag': [etag],
          }
        : {};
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
        authorizerProvider.overrideWithValue(_Authorizer()),
        deviceUnlockerProvider.overrideWithValue(_Unlocker()),
        deviceNamerProvider.overrideWithValue(() async => 'Test phone'),
        snapshotCacheProvider.overrideWithValue(MemorySnapshotCache()),
        photoPickerProvider.overrideWithValue(_Photos()),
        nowProvider.overrideWithValue(() => DateTime(2026, 11, 21, 14)),
      ],
      retry: (_, _) => null,
      child: const SoithoApp(),
    );
  }

  Future<void> openMore(WidgetTester tester, String key) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    // The old "Thêm" entries now live where they belong.
    final (tab, first) = switch (key) {
      'more-reconciliation' => ('Giao dịch', 'reconciliation'),
      'more-sessions' => ('Tổng quan', 'account'),
      _ => ('Sức khỏe', 'health-food'),
    };
    await tester.tap(find.widgetWithText(NavigationDestination, tab));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(Key(first)));
    await tester.pumpAndSettle();
    if (key == 'more-sessions') {
      await tester.tap(find.byKey(const Key('account-sessions')));
      await tester.pumpAndSettle();
    }
  }

  testWidgets(
    'a gap is explained once, with one idempotency key, and can be deleted',
    (tester) async {
      await openMore(tester, 'more-reconciliation');
      expect(find.text('Tiền ra chưa rõ'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('gap-g1')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('entry-amount')), '400000');
      await tester.tap(find.byKey(const Key('entry-save')));
      await tester.pumpAndSettle();
      expect(find.text('Tối đa 300.000 ₫ (phần còn chưa rõ).'), findsOneWidget);
      expect(
        server.paths.where((p) => p.endsWith('manual-transactions')),
        isEmpty,
      );

      await tester.enterText(find.byKey(const Key('entry-amount')), '300000');
      await tester.enterText(find.byKey(const Key('entry-note')), 'Đi chợ');
      await tester.tap(find.byKey(const Key('entry-save')));
      await tester.pumpAndSettle();

      final post = server.requests.singleWhere(
        (r) =>
            r.options.method == 'POST' &&
            r.options.path.endsWith('manual-transactions'),
      );
      final key = post.options.headers['Idempotency-Key'] as String;
      expect(
        RegExp(
          r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$',
        ).hasMatch(key),
        isTrue,
      );
      final sent = jsonDecode(post.body) as Map<String, Object?>;
      expect(sent, {
        'gapKey': 'g1',
        'amount': 300000,
        'date': '2026-11-20',
        'category': 'Chung: Ăn uống',
        'note': 'Đi chợ',
      });
      expect(
        find.text('Tiền ra chưa rõ'),
        findsNothing,
        reason: 'the list reloads',
      );
      expect(find.text('Chung: Ăn uống · Đi chợ'), findsOneWidget);

      await tester.drag(
        find.byKey(const ValueKey('manual-40')),
        const Offset(-500, 0),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Xóa'));
      await tester.pumpAndSettle();
      expect(server.paths, contains('/api/v1/finance/manual-transactions/40'));
      expect(find.text('Tiền ra chưa rõ'), findsOneWidget);
    },
  );

  testWidgets('a receipt photo fills the entry for the gap the family picks', (
    tester,
  ) async {
    await openMore(tester, 'more-reconciliation');
    await tester.tap(find.byKey(const Key('scan-receipt')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('receipt-camera')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('receipt-total')), findsOneWidget);
    expect(find.text('250.000 ₫'), findsOneWidget);
    final upload = server.requests.singleWhere(
      (r) => r.options.path.endsWith('receipts/read'),
    );
    expect(upload.options.data, isA<FormData>());

    await tester.tap(find.byKey(const ValueKey('receipt-gap-g1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('entry-save')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(
      server.requests
          .lastWhere((r) => r.options.path.endsWith('manual-transactions'))
          .body,
    ) as Map<String, Object?>;
    expect(sent['amount'], 250000);
    expect(sent['date'], '2026-11-20');
    expect(sent['note'], 'Bách Hóa Xanh · rau, thịt');
    expect(find.text('Đã ghi khoản chi từ hóa đơn.'), findsOneWidget);
    expect(
      find.text('Đối soát'),
      findsOneWidget,
      reason: 'back on reconciliation',
    );
  });

  testWidgets('the overview shows limits, the forecast and what waits for me', (
    tester,
  ) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    final scroll = find.byType(Scrollable).first;
    await tester.scrollUntilVisible(
      find.byKey(const Key('limits-widget')),
      300,
      scrollable: scroll,
    );
    expect(find.text('1 vượt hạn mức'), findsOneWidget);
    expect(find.text('Vượt 500.000 ₫'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.byKey(const Key('debts-widget')),
      300,
      scrollable: scroll,
    );
    expect(find.text('Khoản vay'), findsOneWidget);
    expect(find.text('Trả hết sau 2 kỳ, khoảng 03/2027'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text('1 chờ bạn'),
      300,
      scrollable: scroll,
    );
    expect(find.text('881.785 ₫ mỗi ngày'), findsOneWidget);
  });

  testWidgets('the partner agrees to a request and I ask for one myself', (
    tester,
  ) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    final scroll = find.byType(Scrollable).first;
    await tester.scrollUntilVisible(
      find.byKey(const Key('open-spend')),
      300,
      scrollable: scroll,
    );
    await tester.ensureVisible(find.byKey(const Key('open-spend')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('open-spend')));
    await tester.pumpAndSettle();
    expect(find.text('Sửa máy giặt'), findsOneWidget);

    await tester.tap(find.byKey(const Key('agree-r1')));
    await tester.pumpAndSettle();
    final answer = server.requests.lastWhere(
      (r) => r.options.path.endsWith('/spend-requests/r1/answer'),
    );
    expect(jsonDecode(answer.body), {'approve': true});
    expect(find.text('Đã được đồng ý bởi Sói'), findsOneWidget);

    // A request without an amount is refused in Vietnamese.
    await tester.enterText(find.byKey(const Key('spend-purpose')), 'Quà');
    await tester.tap(find.byKey(const Key('spend-send')));
    await tester.pumpAndSettle();
    expect(find.text('Nhập số tiền lớn hơn 0.'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('spend-amount')), '1500000');
    await tester.tap(find.byKey(const Key('spend-send')));
    await tester.pumpAndSettle();
    final ask = server.requests.lastWhere(
      (r) =>
          r.options.method == 'POST' &&
          r.options.path.endsWith('/finance/spend-requests'),
    );
    expect(jsonDecode(ask.body), {
      'amount': 1500000,
      'purpose': 'Quà',
      'fundKey': 'shared',
    });
    expect(find.text('Đang chờ người kia trả lời'), findsOneWidget);
  });

  testWidgets('the money meeting shows last cycle and saves the notes', (
    tester,
  ) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    final scroll = find.byType(Scrollable).first;
    await tester.scrollUntilVisible(
      find.byKey(const Key('open-meeting')),
      300,
      scrollable: scroll,
    );
    await tester.ensureVisible(find.byKey(const Key('open-meeting')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('open-meeting')));
    await tester.pumpAndSettle();
    expect(
      find.text(
        'Khoảng 30 phút mỗi tháng, ở chỗ thoải mái. Bắt đầu bằng những điều đã ổn.',
      ),
      findsOneWidget,
    );
    await tester.enterText(
      find.byKey(const Key('meeting-notes')),
      'Tháng tới cắt ăn ngoài',
    );
    await tester.scrollUntilVisible(
      find.byKey(const Key('meeting-save')),
      300,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.tap(find.byKey(const Key('meeting-save')));
    await tester.pumpAndSettle();
    expect(meetingNotes, ['Tháng tới cắt ăn ngoài']);
  });

  testWidgets('sync now reports new transactions', (tester) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('sync-now')));
    await tester.pumpAndSettle();
    expect(find.text('Đã đồng bộ, có 2 giao dịch mới.'), findsOneWidget);
  });

  testWidgets('another device can be signed out, this one cannot', (
    tester,
  ) async {
    await openMore(tester, 'more-sessions');
    expect(find.text('Máy này'), findsOneWidget);
    expect(find.byKey(const ValueKey('end-session-7')), findsNothing);
    await tester.tap(find.byKey(const ValueKey('end-session-8')));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Đăng xuất'));
    await tester.pumpAndSettle();
    expect(
      server.requests.where(
        (r) =>
            r.options.method == 'DELETE' &&
            r.options.path.endsWith('/me/sessions/8'),
      ),
      hasLength(1),
    );
  });

  testWidgets(
    'the budget is saved with If-Match; a rule error is shown in Vietnamese',
    (tester) async {
      await tester.pumpWidget(app());
      await tester.pumpAndSettle();
      await tester.tap(find.text('Ngân sách'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('budget-edit')));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('budget-approvalThreshold')),
        '0',
      );
      await tester.tap(find.byKey(const Key('budget-save')));
      await tester.pumpAndSettle();
      expect(find.text('• Mức cần đồng ý phải lớn hơn 0.'), findsOneWidget);

      await tester.enterText(
        find.byKey(const Key('budget-approvalThreshold')),
        '2000000',
      );
      await tester.tap(find.byKey(const Key('budget-save')));
      await tester.pumpAndSettle();
      final put = server.requests.lastWhere((r) => r.options.method == 'PUT');
      expect(put.options.headers['If-Match'], '"v1"');
      expect(budget['approvalThreshold'], 2000000);
      expect(find.text('Đã lưu ngân sách.'), findsOneWidget);
    },
  );

  testWidgets('when the partner saved first, nothing is overwritten', (
    tester,
  ) async {
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    await tester.tap(find.text('Ngân sách'));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('budget-edit')));
    await tester.pumpAndSettle();
    etag = '"partner"';
    await tester.enterText(
      find.byKey(const Key('budget-approvalThreshold')),
      '3000000',
    );
    await tester.tap(find.byKey(const Key('budget-save')));
    await tester.pumpAndSettle();
    expect(find.text('Ngân sách vừa được sửa'), findsOneWidget);
    expect(budget['approvalThreshold'], 1000000);
    await tester.tap(find.text('Tải bản mới'));
    await tester.pumpAndSettle();
    final field = tester.widget<TextField>(
      find.byKey(const Key('budget-approvalThreshold')),
    );
    expect(
      field.controller!.text,
      '1.000.000',
      reason: 'the latest budget is loaded again',
    );
  });

  testWidgets('a food label is read, checked, then rated and saved', (
    tester,
  ) async {
    // A tall phone, so the whole check form is built.
    tester.view.physicalSize = const Size(1080, 6000);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    await openMore(tester, 'more-food');
    await tester.tap(find.byKey(const Key('food-gallery')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('food-read')));
    await tester.pumpAndSettle();
    expect(
      find.text('AI không chắc số này, xem lại nhãn'),
      findsOneWidget,
      reason: 'salt was uncertain',
    );
    await tester.enterText(find.byKey(const Key('food-salt')), '1,2');
    await tester.ensureVisible(find.byKey(const Key('food-analyze')));
    await tester.tap(find.byKey(const Key('food-analyze')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(
      server.requests
          .lastWhere((r) => r.options.path.endsWith('food/analyze'))
          .body,
    ) as Map<String, Object?>;
    expect(sent['save'], true);
    expect((sent['reading']! as Map)['salt'], 1.2);
    expect(find.text('Kết quả'), findsOneWidget);
    expect(find.text('Bánh quy sô-cô-la'), findsOneWidget);
    expect(find.text('Tên trên nhãn: チョコクッキー'), findsOneWidget);
    expect(find.text('Đường: Cao'), findsOneWidget);
    expect(find.text('Ngũ cốc chứa gluten'), findsOneWidget);
    expect(find.byKey(const ValueKey('person-Chồng')), findsOneWidget);
    expect(find.text('⚠ Thực phẩm giàu năng lượng. (WCRF)'), findsOneWidget);
    expect(
      (sent['reading']! as Map)['productNameVi'],
      'Bánh quy sô-cô-la',
      reason: 'the translation is sent back for the history',
    );
  });

  testWidgets('the family health details are saved for personal advice', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(1080, 6000);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    await openMore(tester, 'more-food');
    await tester.tap(find.byKey(const Key('food-members')));
    await tester.pumpAndSettle();
    expect(find.text('Chồng'), findsOneWidget);
    expect(find.text('Vợ'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('member-0-height')), '174');
    await tester.enterText(find.byKey(const Key('member-0-weight')), '72');
    await tester.enterText(find.byKey(const Key('member-1-height')), '156,5');
    await tester.enterText(find.byKey(const Key('member-1-weight')), '52');
    await tester.tap(find.byKey(const Key('members-save')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(
      server.requests
          .lastWhere(
            (r) =>
                r.options.path.endsWith('food/members') &&
                r.options.method == 'PUT',
          )
          .body,
    ) as Map<String, Object?>;
    final members = sent['members']! as List;
    expect(members, hasLength(2));
    expect((members[0] as Map)['name'], 'Chồng');
    expect((members[0] as Map)['sex'], 'Male');
    expect((members[1] as Map)['sex'], 'Female');
    expect((members[1] as Map)['heightCm'], 156.5);
    expect(find.text('Đã lưu thông tin sức khỏe.'), findsOneWidget);
  });

  testWidgets('the health tab shows each person and logs a weigh-in', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(1080, 4000);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(app());
    await tester.pumpAndSettle();
    expect(find.text('Thêm'), findsNothing, reason: 'the More tab is gone');
    await tester.tap(find.widgetWithText(NavigationDestination, 'Sức khỏe'));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('health-h1')), findsOneWidget);
    expect(find.text('72,4 kg'), findsOneWidget);
    expect(find.text('BMI 23,9 · thừa cân'), findsOneWidget);
    await tester.tap(find.byKey(const Key('health-log-h1')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('measure-weight')), '71,9');
    await tester.enterText(find.byKey(const Key('measure-waist')), '88');
    await tester.tap(find.byKey(const Key('measure-save')));
    await tester.pumpAndSettle();
    final sent = jsonDecode(
      server.requests
          .lastWhere((r) => r.options.path.endsWith('health/measurements'))
          .body,
    ) as Map<String, Object?>;
    expect(sent['memberId'], 'h1');
    expect(sent['weightKg'], 71.9);
    expect(sent['waistCm'], 88);
    expect(sent['date'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
    expect(find.byKey(const Key('measure-save')), findsNothing);
    expect(
      server.requests.where((r) => r.options.path.endsWith('/api/v1/health')),
      hasLength(2),
      reason: 'the overview is loaded again after saving',
    );
  });

  test('issue codes become Vietnamese, with amounts formatted', () {
    expect(
      translateIssue(
        'fund_needs_per_month_but_receives',
        'Fund {0} needs {1} per month but receives {2}',
        ['Chung', '10000000', '9000000'],
      ),
      'Quỹ Chung cần 10.000.000 ₫ mỗi tháng nhưng chỉ nhận 9.000.000 ₫.',
    );
    expect(translateIssue('something_new', 'Something new'), 'Something new');
  });

  test('idempotency keys are random UUIDs', () {
    final a = newIdempotencyKey();
    expect(a, hasLength(36));
    expect(a, isNot(newIdempotencyKey()));
  });
}
