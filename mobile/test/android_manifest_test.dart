import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

void main() {
  final manifest = File('android/app/src/main/AndroidManifest.xml')
      .readAsStringSync();

  test('MainActivity keeps the default task affinity, so the sign-in returns to the app', () {
    // taskAffinity="" stops AppAuth's redirect from coming back after "Cho phép".
    expect(manifest.contains('android:taskAffinity'), isFalse);
  });

  test('FlutterFragmentActivity and biometric permission for the app lock', () {
    final activity = File(
      'android/app/src/main/kotlin/vn/digifusion/soitho/MainActivity.kt',
    ).readAsStringSync();
    expect(activity, contains('FlutterFragmentActivity'));
    expect(manifest, contains('android.permission.USE_BIOMETRIC'));
  });

  test('OAuth redirect scheme matches the server client soitho-android', () {
    final gradle = File('android/app/build.gradle.kts').readAsStringSync();
    expect(
      gradle,
      contains(
        'manifestPlaceholders["appAuthRedirectScheme"] = "vn.digifusion.soitho"',
      ),
    );
  });

  test('reminders can ring on time, after a restart, and show their icon', () {
    for (final name in [
      'permission.POST_NOTIFICATIONS',
      'permission.SCHEDULE_EXACT_ALARM',
      'permission.RECEIVE_BOOT_COMPLETED',
      'flutterlocalnotifications.ScheduledNotificationReceiver',
      'flutterlocalnotifications.ScheduledNotificationBootReceiver',
      'flutterlocalnotifications.ActionBroadcastReceiver',
    ]) {
      expect(manifest, contains(name));
    }
    const res = 'android/app/src/main/res';
    expect(File('$res/drawable/ic_stat_task.xml').existsSync(), isTrue);
    expect(
      File('$res/raw/keep.xml').readAsStringSync(),
      contains('@drawable/ic_stat_task'),
    );
  });
}
