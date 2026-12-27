import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/cached.dart';
import '../../data/habit_providers.dart';
import '../../shared/issues.dart';
import '../../shared/money.dart';
import '../../shared/widgets.dart';

/// Ask the partner before an unplanned shared expense, and answer theirs.
class SpendRequestsPage extends ConsumerStatefulWidget {
  const SpendRequestsPage({super.key});

  @override
  ConsumerState<SpendRequestsPage> createState() => _SpendRequestsPageState();
}

class _SpendRequestsPageState extends ConsumerState<SpendRequestsPage> {
  final _amount = TextEditingController();
  final _purpose = TextEditingController();
  String? _fundKey;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _amount.dispose();
    _purpose.dispose();
    super.dispose();
  }

  Future<void> _run(Future<void> Function() action) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await action();
    } on DioException catch (e) {
      final issues = problemIssues(e);
      if (mounted) {
        setState(
          () =>
              _error = issues.isNotEmpty ? issues.join('\n') : describeError(e),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _send(SpendRequestList list) => _run(() async {
    await ref
        .read(habitWritesProvider)
        .ask(
          amount: int.tryParse(_amount.text.trim()) ?? 0,
          fundKey: _fundKey ?? list.funds.first.key,
          purpose: _purpose.text.trim(),
        );
    _amount.clear();
    _purpose.clear();
    if (mounted) {
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text('Đã gửi yêu cầu')));
    }
  });

  @override
  Widget build(BuildContext context) {
    final async = ref.watch(spendRequestsProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Xin đồng thuận trước khi chi')),
      body: RefreshIndicator(
        onRefresh: () async => ref.refresh(spendRequestsProvider.future),
        child: switch (async) {
          AsyncValue(:final value?) => _body(context, value),
          AsyncValue(:final error?) => MessageView.error(
            error,
            onRetry: () => ref.invalidate(spendRequestsProvider),
          ),
          _ => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }

  Widget _body(BuildContext context, SpendRequestList list) {
    final theme = Theme.of(context);
    final pending = list.requests
        .where((r) => r.status == SpendRequestStatus.pending)
        .toList();
    final done = list.requests
        .where((r) => r.status != SpendRequestStatus.pending)
        .toList();
    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
      children: [
        Text(
          'Hỏi người kia trước khi chi khoản chung ngoài kế hoạch từ ${formatVnd(list.approvalThreshold)}. Quỹ riêng không cần hỏi.',
          style: theme.textTheme.bodySmall,
        ),
        const SizedBox(height: 8),
        for (final r in pending)
          _RequestCard(
            r,
            busy: _busy,
            onAnswer: (approve) => _run(
              () =>
                  ref.read(habitWritesProvider).answer(r.id, approve: approve),
            ),
          ),
        if (list.funds.isNotEmpty) ...[
          const SizedBox(height: 8),
          Text('Xin chi', style: theme.textTheme.titleSmall),
          const SizedBox(height: 8),
          TextField(
            key: const Key('spend-amount'),
            controller: _amount,
            keyboardType: TextInputType.number,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly],
            decoration: const InputDecoration(
              labelText: 'Số tiền (₫)',
              border: OutlineInputBorder(),
            ),
          ),
          const SizedBox(height: 8),
          DropdownButtonFormField<String>(
            key: const Key('spend-fund'),
            initialValue: _fundKey ?? list.funds.first.key,
            decoration: const InputDecoration(
              labelText: 'Quỹ',
              border: OutlineInputBorder(),
            ),
            items: [
              for (final f in list.funds)
                DropdownMenuItem(value: f.key, child: Text(f.name)),
            ],
            onChanged: (v) => setState(() => _fundKey = v),
          ),
          const SizedBox(height: 8),
          TextField(
            key: const Key('spend-purpose'),
            controller: _purpose,
            maxLength: 200,
            decoration: const InputDecoration(
              labelText: 'Chi cho việc gì?',
              border: OutlineInputBorder(),
            ),
          ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 8),
              child: Text(
                _error!,
                key: const Key('spend-error'),
                style: TextStyle(color: theme.colorScheme.error),
              ),
            ),
          FilledButton.icon(
            key: const Key('spend-send'),
            onPressed: _busy ? null : () => _send(list),
            icon: const Icon(Icons.send),
            label: const Text('Gửi yêu cầu'),
          ),
        ],
        if (done.isNotEmpty) ...[
          const SizedBox(height: 24),
          Text('Các yêu cầu trước', style: theme.textTheme.titleSmall),
          for (final r in done.take(10))
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: Text('${r.purpose} · ${formatVnd(r.amount)}'),
              subtitle: Text(
                r.status == SpendRequestStatus.approved
                    ? 'Đã được đồng ý bởi ${r.answeredByName}'
                    : 'Cần bàn lại với ${r.answeredByName}',
              ),
            ),
        ],
      ],
    );
  }
}

class _RequestCard extends StatelessWidget {
  const _RequestCard(this.r, {required this.busy, required this.onAnswer});

  final SpendRequest r;
  final bool busy;
  final void Function(bool approve) onAnswer;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(child: Text(r.purpose)),
                Text(formatVnd(r.amount), style: theme.textTheme.titleSmall),
              ],
            ),
            Text(
              '${r.requesterName} · ${r.fundName}',
              style: theme.textTheme.bodySmall?.copyWith(
                color: theme.colorScheme.onSurfaceVariant,
              ),
            ),
            const SizedBox(height: 8),
            if (r.canAnswer)
              Row(
                children: [
                  FilledButton(
                    key: Key('agree-${r.id}'),
                    onPressed: busy ? null : () => onAnswer(true),
                    child: const Text('Đồng ý'),
                  ),
                  const SizedBox(width: 8),
                  OutlinedButton(
                    key: Key('later-${r.id}'),
                    onPressed: busy ? null : () => onAnswer(false),
                    child: const Text('Để bàn lại'),
                  ),
                ],
              )
            else
              const Text('Đang chờ người kia trả lời'),
          ],
        ),
      ),
    );
  }
}
