/// The choices of the "Lặp lại" part of the form, to and from the RFC 5545
/// rule the server stores. The server checks and completes the rule.
class RepeatChoice {
  const RepeatChoice({
    this.frequency = '',
    this.interval = 1,
    this.days = const {},
    this.monthDay,
    this.until,
  });

  /// "", "DAILY", "WEEKLY", "MONTHLY" or "YEARLY".
  final String frequency;
  final int interval;

  /// "MO" to "SU", for a weekly rule.
  final Set<String> days;

  /// The day a monthly rule is for; in a short month the due date is earlier.
  final int? monthDay;

  /// yyyy-MM-dd.
  final String? until;

  static const dayCodes = ['MO', 'TU', 'WE', 'TH', 'FR', 'SA', 'SU'];

  factory RepeatChoice.parse(String? rule) {
    if (rule == null || rule.isEmpty) return const RepeatChoice();
    final parts = {
      for (final part in rule.split(';'))
        if (part.contains('='))
          part.substring(0, part.indexOf('=')): part.substring(
            part.indexOf('=') + 1,
          ),
    };
    final monthDays = [
      for (final d in (parts['BYMONTHDAY'] ?? '').split(',')) ?int.tryParse(d),
    ];
    final until = parts['UNTIL'];
    return RepeatChoice(
      frequency: parts['FREQ'] ?? '',
      interval: int.tryParse(parts['INTERVAL'] ?? '') ?? 1,
      days: {
        for (final d in (parts['BYDAY'] ?? '').split(','))
          if (dayCodes.contains(d)) d,
      },
      // -1 is the last day of the month; 28,29,30 stands for the 30th.
      monthDay: monthDays.isEmpty
          ? null
          : monthDays.contains(-1)
          ? 31
          : monthDays.reduce((a, b) => a > b ? a : b),
      until: until == null || until.length < 8
          ? null
          : '${until.substring(0, 4)}-${until.substring(4, 6)}-'
                '${until.substring(6, 8)}',
    );
  }

  /// The rule for a task due on [due]. [dueChanged] is false while the date
  /// is the one the task had, so "ngày 31" survives being edited in a month
  /// of 30 days.
  String toRule(
    DateTime due, {
    required bool dueChanged,
    required bool fromCompletion,
  }) {
    if (frequency.isEmpty) return '';
    final day = dueChanged ? due.day : monthDay ?? due.day;
    return [
      'FREQ=$frequency',
      'INTERVAL=$interval',
      if (frequency == 'WEEKLY' && days.isNotEmpty && !fromCompletion)
        'BYDAY=${dayCodes.where(days.contains).join(',')}',
      if (frequency == 'MONTHLY')
        switch (day) {
          31 => 'BYMONTHDAY=-1',
          30 => 'BYMONTHDAY=28,29,30;BYSETPOS=-1',
          _ => 'BYMONTHDAY=$day',
        },
      if (until != null) 'UNTIL=${until!.replaceAll('-', '')}',
    ].join(';');
  }
}
