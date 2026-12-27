import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/cached.dart';
import '../../data/habit_providers.dart';
import '../../shared/dates.dart';
import '../../shared/issues.dart';
import '../../shared/money.dart';
import '../../shared/widgets.dart';
import '../overview/overview_cards.dart';
import '../overview/overview_habits.dart';

/// The monthly money meeting: last cycle at a glance, three questions, notes.
class MoneyMeetingPage extends ConsumerStatefulWidget {
  const MoneyMeetingPage({super.key});

  @override
  ConsumerState<MoneyMeetingPage> createState() => _MoneyMeetingPageState();
}

class _MoneyMeetingPageState extends ConsumerState<MoneyMeetingPage> {
  final _notes = TextEditingController();
  bool _saving = false;
  String? _error;

  @override
  void dispose() {
    _notes.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await ref.read(habitWritesProvider).saveNotes(_notes.text);
      _notes.clear();
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(const SnackBar(content: Text('Đã lưu ghi chú')));
      }
    } on DioException catch (e) {
      final issues = problemIssues(e);
      if (mounted) {
        setState(
          () =>
              _error = issues.isNotEmpty ? issues.join('\n') : describeError(e),
        );
      }
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(moneyMeetingProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Họp tiền hằng tháng')),
      body: RefreshIndicator(
        onRefresh: () async => ref.refresh(moneyMeetingProvider.future),
        child: switch (async) {
          AsyncValue(:final value?) => _body(context, value),
          AsyncValue(:final error?) => MessageView.error(
            error,
            onRetry: () => ref.invalidate(moneyMeetingProvider),
          ),
          _ => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }

  Widget _body(BuildContext context, MoneyMeeting m) {
    final theme = Theme.of(context);
    final quiet = theme.textTheme.bodySmall?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
      children: [
        Text(
          'Khoảng 30 phút mỗi tháng, ở chỗ thoải mái. Bắt đầu bằng những điều đã ổn.',
          style: quiet,
        ),
        const SizedBox(height: 12),
        Text(
          'Kỳ ${shortDay(m.cycleStart)} – ${shortDay(m.cycleEnd)}',
          style: theme.textTheme.titleSmall,
        ),
        const SizedBox(height: 8),
        Row(
          children: [
            Expanded(child: Figure('Tiền vào', m.moneyIn, incoming: true)),
            Expanded(child: Figure('Tiền ra', m.moneyOut, incoming: false)),
            Expanded(
              child: Figure('Chênh lệch', m.net.abs(), incoming: m.net >= 0),
            ),
          ],
        ),
        if (m.unrecordedOut > 0)
          Text(
            'Tiền ra gồm ${formatVnd(m.unrecordedOut)} suy ra từ số dư.',
            style: quiet,
          ),
        if (m.uncategorizedOut > 0)
          Text(
            '${formatVnd(m.uncategorizedOut)} chưa có hạng mục nên chưa tính vào hạn mức.',
            style: quiet,
          ),
        if (m.limits.isNotEmpty) ...[
          const SizedBox(height: 16),
          Text(
            'Hạn mức chi tiêu (${m.limits.where((l) => l.level == CategoryLimitLevel.over).length} vượt)',
            style: theme.textTheme.titleSmall,
          ),
          for (final l in m.limits) LimitRow(l),
        ],
        const SizedBox(height: 16),
        Text('Cùng trao đổi', style: theme.textTheme.titleSmall),
        const Text('1. Tháng này điều gì ổn?'),
        const Text('2. Tháng tới nên chỉnh điều gì?'),
        const Text('3. Tháng tới có khoản chi bất thường nào không?'),
        const SizedBox(height: 16),
        TextField(
          key: const Key('meeting-notes'),
          controller: _notes,
          minLines: 3,
          maxLines: 6,
          maxLength: 2000,
          decoration: const InputDecoration(
            labelText: 'Ghi chú của hai vợ chồng',
            border: OutlineInputBorder(),
          ),
        ),
        if (_error != null)
          Text(
            _error!,
            key: const Key('meeting-error'),
            style: TextStyle(color: theme.colorScheme.error),
          ),
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            key: const Key('meeting-save'),
            onPressed: _saving ? null : _save,
            icon: const Icon(Icons.save_outlined),
            label: const Text('Lưu ghi chú'),
          ),
        ),
        if (m.notes != null) ...[
          const SizedBox(height: 16),
          Text(
            'Ghi chú gần nhất: ${m.notes!.userName}',
            style: theme.textTheme.titleSmall,
          ),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Text(m.notes!.text, key: const Key('meeting-last-notes')),
            ),
          ),
        ],
      ],
    );
  }
}
