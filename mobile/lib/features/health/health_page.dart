import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../api/generated/soitho_api.dart';
import '../../app/providers.dart';
import '../../data/cached.dart';
import '../../shared/issues.dart';
import '../../shared/widgets.dart';

final healthProvider = FutureProvider.autoDispose<HealthOverview>(
  (ref) => ref.read(apiProvider).getHealth(),
);

final _measurementsProvider = FutureProvider.autoDispose
    .family<List<HealthMeasurement>, String>(
      (ref, memberId) =>
          ref.read(apiProvider).listHealthMeasurements(memberId: memberId),
    );

String _number(num v) {
  final s = v.toStringAsFixed(v == v.roundToDouble() ? 0 : 1);
  return s.replaceAll('.', ',');
}

String _date(String iso) {
  final parts = iso.split('-');
  return parts.length == 3 ? '${parts[2]}/${parts[1]}/${parts[0]}' : iso;
}

String _bmiWord(String key) => switch (key) {
  'underweight' => 'thiếu cân',
  'normal' => 'bình thường',
  'overweight' => 'thừa cân',
  'obese' => 'béo phì',
  _ => key,
};

Color _bmiColor(String key) => switch (key) {
  'normal' => const Color(0xFF2E7D32),
  'overweight' || 'underweight' => const Color(0xFFF9A825),
  'obese' => const Color(0xFFC62828),
  _ => Colors.grey,
};

String? _problemDetail(DioException e) {
  final data = e.response?.data;
  final detail = data is Map ? data['detail'] : null;
  return detail is String ? translateMessage(detail) : null;
}

/// The family's health: each person's weight trend and BMI, a quick way to
/// log a weigh-in, and the food label check with advice for each person.
class HealthPage extends ConsumerWidget {
  const HealthPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(healthProvider);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(
        title: const Text('Sức khỏe'),
        actions: [
          IconButton(
            key: const Key('health-members'),
            tooltip: 'Thông tin từng người',
            onPressed: () => context.push('/health/members'),
            icon: const Icon(Icons.manage_accounts_outlined),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(healthProvider.future),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: [
            Card(
              color: theme.colorScheme.primaryContainer,
              child: ListTile(
                key: const Key('health-food'),
                leading: const Icon(Icons.qr_code_scanner, size: 32),
                title: const Text('Chụp nhãn thực phẩm'),
                subtitle: const Text(
                  'Xem đường, muối, chất béo, phụ gia và khuyến cáo cho từng người',
                ),
                onTap: () => context.go('/health/food'),
              ),
            ),
            const SizedBox(height: 8),
            switch (async) {
              AsyncValue(:final value?) when (value.members ?? []).isEmpty =>
                _Empty(onAdd: () => context.push('/health/members')),
              AsyncValue(:final value?) => Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  for (final m in value.members!) _MemberCard(m),
                  Text(
                    'BMI theo ngưỡng cho người châu Á (WHO 2004), vòng eo theo ngưỡng IDF (nam 90 cm, nữ 80 cm). Nên cân mỗi tuần một lần, cùng giờ buổi sáng. Thông tin chỉ để tham khảo, không thay lời khuyên của bác sĩ.',
                    style: theme.textTheme.bodySmall,
                  ),
                ],
              ),
              AsyncValue(:final error?) => Padding(
                padding: const EdgeInsets.only(top: 32),
                child: Text(describeError(error), textAlign: TextAlign.center),
              ),
              _ => const Padding(
                padding: EdgeInsets.only(top: 32),
                child: Center(child: CircularProgressIndicator()),
              ),
            },
          ],
        ),
      ),
    );
  }
}

class _Empty extends StatelessWidget {
  const _Empty({required this.onAdd});
  final VoidCallback onAdd;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 24),
      child: Column(
        children: [
          const Icon(Icons.monitor_weight_outlined, size: 48),
          const SizedBox(height: 8),
          const Text(
            'Nhập chiều cao, cân nặng của hai vợ chồng để theo dõi và nhận khuyến cáo khi chụp nhãn.',
            textAlign: TextAlign.center,
          ),
          const SizedBox(height: 12),
          FilledButton(
            key: const Key('health-add-members'),
            onPressed: onAdd,
            child: const Text('Nhập thông tin'),
          ),
        ],
      ),
    );
  }
}

class _MemberCard extends ConsumerWidget {
  const _MemberCard(this.s);
  final HealthMemberSummary s;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final m = s.member!;
    final quiet = theme.textTheme.bodySmall?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    final bmiClass = s.bmiClass ?? '';
    final change = s.change30DaysKg;
    final points = s.points ?? const <HealthPoint>[];
    return Card(
      key: ValueKey('health-${m.id}'),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(m.name ?? '', style: theme.textTheme.titleMedium),
                ),
                TextButton(
                  onPressed: () => context.push('/health/member/${m.id}'),
                  child: const Text('Lịch sử'),
                ),
              ],
            ),
            Wrap(
              spacing: 16,
              runSpacing: 4,
              crossAxisAlignment: WrapCrossAlignment.end,
              children: [
                Text(
                  '${_number(m.weightKg ?? 0)} kg',
                  style: theme.textTheme.headlineSmall,
                ),
                if (s.bmi != null)
                  Chip(
                    visualDensity: VisualDensity.compact,
                    backgroundColor: _bmiColor(bmiClass)
                        .withValues(alpha: 0.15),
                    label: Text(
                      'BMI ${_number(s.bmi!)} · ${_bmiWord(bmiClass)}',
                    ),
                  ),
                if (change != null)
                  Text(
                    '${change > 0 ? '+' : ''}${_number(change)} kg so với 30 ngày trước',
                    style: quiet,
                  ),
              ],
            ),
            Text(
              [
                'Cao ${_number(m.heightCm ?? 0)} cm',
                if (m.waistCm != null) 'eo ${_number(m.waistCm!)} cm',
                if (s.healthyWeightMinKg != null)
                  'cân nặng khỏe mạnh ${_number(s.healthyWeightMinKg!)}–${_number(s.healthyWeightMaxKg!)} kg',
                if ((s.lastMeasuredDate ?? '').isNotEmpty)
                  'đo ngày ${_date(s.lastMeasuredDate!)}',
              ].join(' · '),
              style: quiet,
            ),
            if (points.length >= 2) ...[
              const SizedBox(height: 8),
              SizedBox(
                height: 72,
                width: double.infinity,
                child: CustomPaint(
                  painter: _WeightPainter(
                    [for (final p in points) (p.weightKg ?? 0).toDouble()],
                    color: theme.colorScheme.primary,
                    band: s.healthyWeightMaxKg?.toDouble(),
                  ),
                ),
              ),
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  Text(_date(points.first.date ?? ''), style: quiet),
                  Text(_date(points.last.date ?? ''), style: quiet),
                ],
              ),
            ],
            for (final n in s.notes ?? const <FoodNote>[])
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  '${n.level?.toJson() == 'Caution' ? '⚠ ' : ''}${n.textVi ?? ''}',
                  style: n.level?.toJson() == 'Caution'
                      ? TextStyle(color: theme.colorScheme.error)
                      : null,
                ),
              ),
            const SizedBox(height: 8),
            OutlinedButton.icon(
              key: Key('health-log-${m.id}'),
              onPressed: () => showModalBottomSheet<void>(
                context: context,
                isScrollControlled: true,
                builder: (_) => MeasurementSheet(member: m),
              ),
              icon: const Icon(Icons.monitor_weight_outlined),
              label: const Text('Ghi cân nặng'),
            ),
          ],
        ),
      ),
    );
  }
}

/// The weight curve; the dashed line is the top of the healthy range.
class _WeightPainter extends CustomPainter {
  _WeightPainter(this.values, {required this.color, this.band});
  final List<double> values;
  final Color color;
  final double? band;

  @override
  void paint(Canvas canvas, Size size) {
    if (values.length < 2) return;
    var low = values.reduce((a, b) => a < b ? a : b);
    var high = values.reduce((a, b) => a > b ? a : b);
    if (band != null && band! > low - 3 && band! < high + 3) {
      low = low < band! ? low : band!;
      high = high > band! ? high : band!;
    }
    final span = (high - low).abs() < 0.5 ? 1.0 : high - low;
    double y(double v) =>
        size.height - 4 - (v - low) / span * (size.height - 8);
    double x(int i) => i * size.width / (values.length - 1);
    if (band != null && band! >= low && band! <= high) {
      final dash = Paint()
        ..color = const Color(0xFF2E7D32)
        ..strokeWidth = 1;
      for (var dx = 0.0; dx < size.width; dx += 8) {
        canvas.drawLine(Offset(dx, y(band!)), Offset(dx + 4, y(band!)), dash);
      }
    }
    final path = Path()..moveTo(x(0), y(values[0]));
    for (var i = 1; i < values.length; i++) {
      path.lineTo(x(i), y(values[i]));
    }
    canvas.drawPath(
      path,
      Paint()
        ..color = color
        ..strokeWidth = 2
        ..style = PaintingStyle.stroke,
    );
    canvas.drawCircle(
      Offset(x(values.length - 1), y(values.last)),
      3,
      Paint()..color = color,
    );
  }

  @override
  bool shouldRepaint(covariant _WeightPainter old) =>
      old.values != values || old.band != band;
}

/// Log a weigh-in: weight (usual), height or waist (now and then), any day up to today.
class MeasurementSheet extends ConsumerStatefulWidget {
  const MeasurementSheet({super.key, required this.member});
  final FoodMember member;

  @override
  ConsumerState<MeasurementSheet> createState() => _MeasurementSheetState();
}

class _MeasurementSheetState extends ConsumerState<MeasurementSheet> {
  final _weight = TextEditingController();
  final _height = TextEditingController();
  final _waist = TextEditingController();
  DateTime _day = DateTime.now();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _weight.dispose();
    _height.dispose();
    _waist.dispose();
    super.dispose();
  }

  num? _num(TextEditingController c) =>
      num.tryParse(c.text.trim().replaceAll(',', '.'));

  String get _iso =>
      '${_day.year.toString().padLeft(4, '0')}-${_day.month.toString().padLeft(2, '0')}-${_day.day.toString().padLeft(2, '0')}';

  Future<void> _save() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref
          .read(apiProvider)
          .addHealthMeasurement(
            body: HealthMeasurementInput(
              memberId: widget.member.id,
              date: _iso,
              weightKg: _num(_weight),
              heightCm: _num(_height),
              waistCm: _num(_waist),
            ),
          );
      ref.invalidate(healthProvider);
      ref.invalidate(_measurementsProvider);
      if (mounted) Navigator.of(context).pop();
    } on DioException catch (e) {
      if (mounted) {
        setState(() => _error = _problemDetail(e) ?? describeError(e));
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    const deco = InputDecoration(border: OutlineInputBorder(), isDense: true);
    final theme = Theme.of(context);
    return Padding(
      padding: EdgeInsets.fromLTRB(
        16,
        16,
        16,
        16 + MediaQuery.of(context).viewInsets.bottom,
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(
            'Ghi số đo: ${widget.member.name ?? ''}',
            style: theme.textTheme.titleMedium,
          ),
          const SizedBox(height: 4),
          Text(
            'Cân buổi sáng, sau khi đi vệ sinh, trước khi ăn, mặc đồ mỏng. Vòng eo đo ngang rốn, thở ra nhẹ.',
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: 12),
          TextField(
            key: const Key('measure-weight'),
            controller: _weight,
            autofocus: true,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            decoration: deco.copyWith(labelText: 'Cân nặng (kg)'),
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              Expanded(
                child: TextField(
                  key: const Key('measure-waist'),
                  controller: _waist,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  decoration: deco.copyWith(
                    labelText: 'Vòng eo (cm)',
                    helperText: 'Không bắt buộc',
                  ),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: TextField(
                  key: const Key('measure-height'),
                  controller: _height,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  decoration: deco.copyWith(
                    labelText: 'Chiều cao (cm)',
                    helperText: 'Khi có thay đổi',
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            onPressed: () async {
              final now = DateTime.now();
              final picked = await showDatePicker(
                context: context,
                initialDate: _day,
                firstDate: DateTime(now.year - 5),
                lastDate: now,
              );
              if (picked != null) setState(() => _day = picked);
            },
            icon: const Icon(Icons.event),
            label: Text('Ngày đo: ${_date(_iso)}'),
          ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(
                _error!,
                key: const Key('measure-error'),
                style: TextStyle(color: theme.colorScheme.error),
              ),
            ),
          const SizedBox(height: 12),
          FilledButton(
            key: const Key('measure-save'),
            onPressed: _busy ? null : _save,
            child: const Text('Lưu'),
          ),
        ],
      ),
    );
  }
}

/// Every measurement of one person, newest first; a mistaken entry can be deleted.
class MemberHistoryPage extends ConsumerWidget {
  const MemberHistoryPage({super.key, required this.memberId});
  final String memberId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(_measurementsProvider(memberId));
    final name = ref
        .watch(healthProvider)
        .value
        ?.members
        ?.map((x) => x.member)
        .firstWhere((x) => x?.id == memberId, orElse: () => null)
        ?.name;
    return Scaffold(
      appBar: AppBar(
        title: Text(name == null ? 'Lịch sử đo' : 'Lịch sử đo: $name'),
      ),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(_measurementsProvider(memberId).future),
        child: switch (async) {
          AsyncValue(:final value?) when value.isEmpty => const MessageView(
            icon: Icons.monitor_weight_outlined,
            message: 'Chưa có lần đo nào.',
          ),
          AsyncValue(:final value?) => ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            children: [
              for (final m in value)
                ListTile(
                  key: ValueKey('measurement-${m.id}'),
                  title: Text(
                    [
                      if (m.weightKg != null) '${_number(m.weightKg!)} kg',
                      if (m.waistCm != null) 'eo ${_number(m.waistCm!)} cm',
                      if (m.heightCm != null) 'cao ${_number(m.heightCm!)} cm',
                    ].join(' · '),
                  ),
                  subtitle: Text(
                    [
                      _date(m.date ?? ''),
                      if ((m.recordedBy ?? '').isNotEmpty) m.recordedBy!,
                    ].join(' · '),
                  ),
                  trailing: IconButton(
                    tooltip: 'Xóa',
                    icon: const Icon(Icons.delete_outline),
                    onPressed: () async {
                      final ok = await showDialog<bool>(
                        context: context,
                        builder: (context) => AlertDialog(
                          title: const Text('Xóa lần đo này?'),
                          actions: [
                            TextButton(
                              onPressed: () => Navigator.pop(context, false),
                              child: const Text('Hủy'),
                            ),
                            FilledButton(
                              onPressed: () => Navigator.pop(context, true),
                              child: const Text('Xóa'),
                            ),
                          ],
                        ),
                      );
                      if (ok != true) return;
                      try {
                        await ref
                            .read(apiProvider)
                            .deleteHealthMeasurement(id: m.id!);
                        ref.invalidate(_measurementsProvider(memberId));
                        ref.invalidate(healthProvider);
                      } on DioException catch (e) {
                        if (context.mounted) {
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(content: Text(describeError(e))),
                          );
                        }
                      }
                    },
                  ),
                ),
            ],
          ),
          AsyncValue(:final error?) => MessageView.error(
            error,
            onRetry: () => ref.invalidate(_measurementsProvider(memberId)),
          ),
          _ => const Center(child: CircularProgressIndicator()),
        },
      ),
    );
  }
}
