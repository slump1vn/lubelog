import 'package:intl/intl.dart';

/// Server dates are "yyyy-MM-dd" Vietnam calendar dates.
DateTime parseDay(String isoDate) {
  final parts = isoDate.split('-').map(int.parse).toList();
  return DateTime(parts[0], parts[1], parts[2]);
}

/// 2026-11-05 -> "5/11".
String shortDay(String isoDate) {
  final d = parseDay(isoDate);
  return '${d.day}/${d.month}';
}

DateTime _dayOnly(DateTime t) => DateTime(t.year, t.month, t.day);

/// Header for a group of transactions: "Hôm nay", "Hôm qua", "Thứ Năm, 19/11",
/// with the year when it is not this year.
String dayHeader(DateTime local, DateTime now) {
  final day = _dayOnly(local);
  final today = _dayOnly(now);
  final diff = today.difference(day).inDays;
  if (diff == 0) return 'Hôm nay';
  if (diff == 1) return 'Hôm qua';
  final weekday = toBeginningOfSentenceCase(
    DateFormat.EEEE('vi_VN').format(local),
  );
  final date = local.year == now.year
      ? DateFormat('d/M', 'vi_VN').format(local)
      : DateFormat('d/M/y', 'vi_VN').format(local);
  return '$weekday, $date';
}

/// "14:05".
String clock(DateTime local) => DateFormat.Hm('vi_VN').format(local);

/// When data was fetched: "14:05" today, otherwise "14:05 19/11".
String savedAtLabel(DateTime savedAt, DateTime now) {
  final local = savedAt.toLocal();
  if (_dayOnly(local) == _dayOnly(now)) return clock(local);
  return '${clock(local)} ${DateFormat('d/M', 'vi_VN').format(local)}';
}

/// The Vietnam calendar date (UTC+7) of a UTC time, as "yyyy-MM-dd": the
/// server's dates are Vietnam dates whatever the phone's time zone.
String vietnamDay(DateTime utc) {
  final vn = utc.toUtc().add(const Duration(hours: 7));
  return '${vn.year.toString().padLeft(4, '0')}-'
      '${vn.month.toString().padLeft(2, '0')}-'
      '${vn.day.toString().padLeft(2, '0')}';
}

/// "yyyy-MM-dd" of a calendar day picked on the phone.
String isoDay(DateTime day) =>
    '${day.year.toString().padLeft(4, '0')}-'
    '${day.month.toString().padLeft(2, '0')}-'
    '${day.day.toString().padLeft(2, '0')}';

/// "14:05 19/11" in the phone's time, for periods that span days.
String shortMoment(DateTime utc) {
  final local = utc.toLocal();
  return '${clock(local)} ${local.day}/${local.month}';
}

/// Calendar days from one "yyyy-MM-dd" to another.
int daysBetween(String from, String to) =>
    _utcDay(to).difference(_utcDay(from)).inDays;

DateTime _utcDay(String isoDate) {
  final d = parseDay(isoDate);
  return DateTime.utc(d.year, d.month, d.day);
}

/// A due date: "Hôm nay", "Ngày mai", "Hôm qua", "T5 24/12", or with the year
/// when it is another one.
String dueDayLabel(String isoDate, String today) {
  final d = parseDay(isoDate);
  return switch (daysBetween(today, isoDate)) {
    0 => 'Hôm nay',
    1 => 'Ngày mai',
    -1 => 'Hôm qua',
    _ when d.year == parseDay(today).year =>
      '${weekdayShort(d.weekday)} ${d.day}/${d.month}',
    _ => '${d.day}/${d.month}/${d.year}',
  };
}

/// DateTime.weekday (1 is Monday) as "T2" to "T7" and "CN".
String weekdayShort(int weekday) =>
    weekday == DateTime.sunday ? 'CN' : 'T${weekday + 1}';
