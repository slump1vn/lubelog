import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../app/providers.dart';
import '../../data/cached.dart';
import '../../shared/issues.dart';
import '../../shared/widgets.dart';
import '../health/health_page.dart';

final foodMembersProvider = FutureProvider.autoDispose<FoodMemberSet>(
  (ref) => ref.read(apiProvider).getFoodMembers(),
);

const _maxMembers = 6;

const _activityNames = <String, String>{
  'Light': 'Vận động nhẹ (văn phòng, ít tập)',
  'Moderate': 'Vận động vừa (đi lại nhiều, tập gần như mỗi ngày)',
  'Vigorous': 'Vận động nặng (lao động nặng, tập nặng hằng ngày)',
};

/// One editable row: the controllers of a member's fields.
class _Row {
  _Row(FoodMember? m, {String? defaultName, String? defaultSex})
    : id = m?.id ?? '',
      name = TextEditingController(text: m?.name ?? defaultName ?? ''),
      birthYear = TextEditingController(text: m?.birthYear?.toString() ?? ''),
      height = TextEditingController(text: _text(m?.heightCm)),
      weight = TextEditingController(text: _text(m?.weightKg)),
      sex = m?.sex?.toJson() ?? defaultSex ?? 'Male',
      activity = m?.activity?.toJson() ?? 'Light';

  final String id;
  final TextEditingController name;
  final TextEditingController birthYear;
  final TextEditingController height;
  final TextEditingController weight;
  String sex;
  String activity;

  static String _text(num? v) => v == null
      ? ''
      : '$v'.replaceAll(RegExp(r'\.0$'), '').replaceAll('.', ',');

  static num? _number(TextEditingController c) =>
      num.tryParse(c.text.trim().replaceAll(',', '.'));

  bool get isEmpty =>
      name.text.trim().isEmpty && height.text.isEmpty && weight.text.isEmpty;

  Map<String, Object?> toJson() => {
    'id': id,
    'name': name.text.trim(),
    'sex': sex,
    'birthYear': int.tryParse(birthYear.text.trim()),
    'heightCm': _number(height) ?? 0,
    'weightKg': _number(weight) ?? 0,
    'activity': activity,
  };

  void dispose() {
    name.dispose();
    birthYear.dispose();
    height.dispose();
    weight.dispose();
  }
}

/// Height, weight, birth year and activity of each adult, so every scan shows
/// what one serving means for each of them. Shared within the family, never
/// sent to the AI.
class FoodMembersPage extends ConsumerWidget {
  const FoodMembersPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(foodMembersProvider);
    return Scaffold(
      appBar: AppBar(title: const Text('Sức khỏe gia đình')),
      body: switch (async) {
        AsyncValue(:final value?) => _MembersForm(
          members: value.members ?? const [],
        ),
        AsyncValue(:final error?) => MessageView.error(
          error,
          onRetry: () => ref.invalidate(foodMembersProvider),
        ),
        _ => const Center(child: CircularProgressIndicator()),
      },
    );
  }
}

class _MembersForm extends ConsumerStatefulWidget {
  const _MembersForm({required this.members});
  final List<FoodMember> members;

  @override
  ConsumerState<_MembersForm> createState() => _MembersFormState();
}

class _MembersFormState extends ConsumerState<_MembersForm> {
  late final List<_Row> _rows;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _rows = widget.members.isEmpty
        ? [
            _Row(null, defaultName: 'Chồng', defaultSex: 'Male'),
            _Row(null, defaultName: 'Vợ', defaultSex: 'Female'),
          ]
        : [for (final m in widget.members) _Row(m)];
  }

  @override
  void dispose() {
    for (final r in _rows) {
      r.dispose();
    }
    super.dispose();
  }

  Future<void> _save({bool delete = false}) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final members = delete
          ? const <FoodMember>[]
          : [
              for (final r in _rows)
                if (!r.isEmpty &&
                    (r.height.text.isNotEmpty || r.weight.text.isNotEmpty))
                  FoodMember.fromJson(r.toJson()),
            ];
      final result = await ref
          .read(apiProvider)
          .saveFoodMembers(body: FoodMembersInput(members: members));
      if (!mounted) return;
      ref.invalidate(foodMembersProvider);
      ref.invalidate(healthProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(translateMessage(result.message ?? 'Đã lưu.'))),
      );
      if (delete) Navigator.of(context).maybePop();
    } on DioException catch (e) {
      final data = e.response?.data;
      final detail = data is Map ? data['detail'] : null;
      if (mounted) {
        setState(
          () => _error = detail is String
              ? translateMessage(detail)
              : describeError(e),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    const deco = InputDecoration(border: OutlineInputBorder(), isDense: true);
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        Text(
          'Không bắt buộc. Có chiều cao và cân nặng, mỗi lần quét nhãn sẽ cho biết một khẩu phần chiếm bao nhiêu phần năng lượng, đường, chất béo, muối mỗi ngày của từng người. Thông tin dùng chung trong gia đình, lưu ở máy chủ nhà mình và không gửi cho AI.',
          style: theme.textTheme.bodyMedium,
        ),
        const SizedBox(height: 16),
        for (var i = 0; i < _rows.length; i++)
          Card(
            key: ValueKey('member-$i'),
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Column(
                children: [
                  TextField(
                    key: Key('member-$i-name'),
                    controller: _rows[i].name,
                    decoration: deco.copyWith(labelText: 'Tên gọi'),
                  ),
                  const SizedBox(height: 8),
                  SegmentedButton<String>(
                    segments: const [
                      ButtonSegment(value: 'Male', label: Text('Nam')),
                      ButtonSegment(value: 'Female', label: Text('Nữ')),
                    ],
                    selected: {_rows[i].sex},
                    onSelectionChanged: (v) =>
                        setState(() => _rows[i].sex = v.first),
                  ),
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      Expanded(
                        child: TextField(
                          key: Key('member-$i-height'),
                          controller: _rows[i].height,
                          keyboardType: const TextInputType.numberWithOptions(
                            decimal: true,
                          ),
                          decoration: deco.copyWith(labelText: 'Cao (cm)'),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: TextField(
                          key: Key('member-$i-weight'),
                          controller: _rows[i].weight,
                          keyboardType: const TextInputType.numberWithOptions(
                            decimal: true,
                          ),
                          decoration: deco.copyWith(labelText: 'Nặng (kg)'),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: TextField(
                          key: Key('member-$i-year'),
                          controller: _rows[i].birthYear,
                          keyboardType: TextInputType.number,
                          decoration: deco.copyWith(labelText: 'Năm sinh'),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  DropdownButtonFormField<String>(
                    initialValue: _rows[i].activity,
                    isExpanded: true,
                    decoration: deco.copyWith(labelText: 'Mức vận động'),
                    items: [
                      for (final e in _activityNames.entries)
                        DropdownMenuItem(value: e.key, child: Text(e.value)),
                    ],
                    onChanged: (v) =>
                        setState(() => _rows[i].activity = v ?? 'Light'),
                  ),
                ],
              ),
            ),
          ),
        Text(
          'Không nhập năm sinh thì tạm tính 35 tuổi. Chỉ dùng cho người lớn.',
          style: theme.textTheme.bodySmall,
        ),
        if (_error != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(
              _error!,
              key: const Key('members-error'),
              style: TextStyle(color: theme.colorScheme.error),
            ),
          ),
        const SizedBox(height: 12),
        FilledButton(
          key: const Key('members-save'),
          onPressed: _busy ? null : _save,
          child: const Text('Lưu'),
        ),
        if (_rows.length < _maxMembers)
          TextButton(
            onPressed: _busy
                ? null
                : () => setState(() => _rows.add(_Row(null))),
            child: const Text('Thêm người'),
          ),
        if (widget.members.isNotEmpty)
          TextButton(
            onPressed: _busy ? null : () => _save(delete: true),
            child: Text(
              'Xóa thông tin sức khỏe',
              style: TextStyle(color: theme.colorScheme.error),
            ),
          ),
      ],
    );
  }
}
