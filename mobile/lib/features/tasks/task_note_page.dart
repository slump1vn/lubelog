import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../app/providers.dart';
import '../../data/cached.dart';
import '../../data/task_providers.dart';
import '../../data/write_api.dart';
import '../../shared/issues.dart';
import '../../shared/photos.dart';

/// Opens the reader of handwritten notes over the tabs.
Future<void> openTaskNote(BuildContext context, TaskList list) =>
    Navigator.of(context, rootNavigator: true).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => TaskNotePage(list: list),
      ),
    );

/// One line the AI found, which the person can still change or untick.
class _Row {
  _Row(TaskDraft draft)
    : title = TextEditingController(text: draft.title),
      date = draft.dueDate == null || draft.dueDate!.isEmpty
          ? null
          : draft.dueDate,
      time = draft.dueTime == null || draft.dueTime!.isEmpty
          ? null
          : draft.dueTime,
      assigneeId = draft.assigneeId ?? 0,
      important = draft.important ?? false,
      notes = draft.notes ?? '',
      // A task that is open already is not added twice by accident.
      use = !(draft.duplicate ?? false),
      flags = [
        if (draft.unsure ?? false) 'Chữ khó đọc, xem lại kỹ.',
        for (final w in draft.warnings ?? const <String>[]) translateMessage(w),
      ];

  final TextEditingController title;
  String? date;
  String? time;
  int assigneeId;
  bool important;
  final String notes;
  bool use;
  final List<String> flags;
}

/// Photograph a handwritten to-do note; the AI proposes a list, the person
/// checks it, and only then are the ticked tasks added.
class TaskNotePage extends ConsumerStatefulWidget {
  const TaskNotePage({super.key, required this.list});

  final TaskList list;

  @override
  ConsumerState<TaskNotePage> createState() => _TaskNotePageState();
}

class _TaskNotePageState extends ConsumerState<TaskNotePage> {
  static const _maxPhotos = 3;
  final List<PickedPhoto> _photos = [];
  List<_Row>? _rows;
  bool _busy = false;
  String? _error;
  // One key per reading, so that pressing Save twice adds each task once.
  final _key = newIdempotencyKey();

  @override
  void dispose() {
    for (final r in _rows ?? const <_Row>[]) {
      r.title.dispose();
    }
    super.dispose();
  }

  Future<void> _add(PhotoFrom from) async {
    final picker = ref.read(photoPickerProvider);
    final room = _maxPhotos - _photos.length;
    final picked = from == PhotoFrom.camera
        ? [?await picker.pickOne(from)]
        : await picker.pickMany(room);
    if (!mounted) return;
    setState(() => _photos.addAll(picked.take(room)));
  }

  Future<void> _read() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final result = await ref
          .read(apiProvider)
          .readTaskNote(
            files: [
              for (final p in _photos)
                MultipartFile.fromBytes(p.bytes, filename: p.name),
            ],
          );
      if (!mounted) return;
      if (result.success != true || (result.items ?? const []).isEmpty) {
        setState(
          () => _error = translateMessage(
            result.message ?? 'Không đọc được ghi chép.',
          ),
        );
        return;
      }
      setState(() => _rows = [for (final d in result.items!) _Row(d)]);
    } on DioException catch (e) {
      if (mounted) setState(() => _error = describeError(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  TaskInput _input(_Row r) => TaskInput(
    title: r.title.text.trim(),
    notes: r.notes,
    assigneeId: r.assigneeId,
    dueDate: r.date ?? '',
    dueTime: r.date == null ? '' : r.time ?? '',
    important: r.important,
    reminderMinutes: r.date == null ? [] : [0],
  );

  Future<void> _save() async {
    final rows = [
      for (final r in _rows!)
        if (r.use && r.title.text.trim().isNotEmpty) r,
    ];
    if (rows.isEmpty) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final result = await ref.read(tasksProvider.notifier).addMany([
        for (final r in rows) _input(r),
      ], idempotencyKey: _key);
      if (!mounted) return;
      final failed = result.failed ?? const [];
      if (failed.isEmpty) {
        Navigator.pop(context);
        return;
      }
      // What was added is on the list now; keep only what failed.
      final failedAt = {for (final f in failed) f.index ?? -1};
      setState(() {
        _rows = [
          for (var i = 0; i < rows.length; i++)
            if (failedAt.contains(i)) rows[i],
        ];
        _error = [
          'Đã thêm ${result.added ?? 0} việc. Chưa thêm được:',
          for (final f in failed)
            '${f.title}: ${translateMessage(f.message ?? '')}',
        ].join('\n');
      });
    } on Object catch (e) {
      if (mounted) setState(() => _error = describeError(e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _pickDate(_Row r) async {
    final now = DateTime.now();
    final picked = await showDatePicker(
      context: context,
      initialDate: DateTime.tryParse(r.date ?? '') ?? now,
      firstDate: DateTime(now.year - 1),
      lastDate: DateTime(now.year + 5),
    );
    if (picked == null || !mounted) return;
    setState(
      () => r.date =
          '${picked.year}-${picked.month.toString().padLeft(2, '0')}-${picked.day.toString().padLeft(2, '0')}',
    );
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final rows = _rows;
    return Scaffold(
      appBar: AppBar(title: const Text('Đọc ghi chép viết tay')),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (rows == null) ..._pick(theme) else ..._check(rows, theme),
          if (_busy) ...[
            const SizedBox(height: 24),
            const Center(child: CircularProgressIndicator()),
            const SizedBox(height: 8),
            const Text(
              'AI đang làm việc, mỗi ảnh có thể mất tới một phút.',
              textAlign: TextAlign.center,
            ),
          ],
          if (_error != null) ...[
            const SizedBox(height: 16),
            Text(
              _error!,
              key: const Key('task-note-error'),
              style: TextStyle(color: theme.colorScheme.error),
            ),
          ],
        ],
      ),
    );
  }

  List<Widget> _pick(ThemeData theme) => [
    Text(
      'Chụp 1 đến 3 ảnh của ghi chép viết tay về việc cần làm. AI ở nhà đọc chữ, anh chị xem lại danh sách rồi mới thêm vào việc nhà. Ảnh không được lưu.',
      style: theme.textTheme.bodyMedium,
    ),
    const SizedBox(height: 16),
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (var i = 0; i < _photos.length; i++)
          Stack(
            children: [
              ClipRRect(
                borderRadius: BorderRadius.circular(8),
                child: Image.memory(
                  _photos[i].bytes,
                  errorBuilder: (_, _, _) => const SizedBox(
                    width: 96,
                    height: 96,
                    child: Icon(Icons.broken_image),
                  ),
                  width: 96,
                  height: 96,
                  fit: BoxFit.cover,
                ),
              ),
              Positioned(
                right: 0,
                top: 0,
                child: IconButton.filledTonal(
                  iconSize: 16,
                  onPressed: _busy
                      ? null
                      : () => setState(() => _photos.removeAt(i)),
                  icon: const Icon(Icons.close),
                ),
              ),
            ],
          ),
      ],
    ),
    const SizedBox(height: 12),
    Row(
      children: [
        Expanded(
          child: OutlinedButton.icon(
            key: const Key('task-note-camera'),
            onPressed: _busy || _photos.length >= _maxPhotos
                ? null
                : () => _add(PhotoFrom.camera),
            icon: const Icon(Icons.photo_camera),
            label: const Text('Chụp'),
          ),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: OutlinedButton.icon(
            key: const Key('task-note-gallery'),
            onPressed: _busy || _photos.length >= _maxPhotos
                ? null
                : () => _add(PhotoFrom.gallery),
            icon: const Icon(Icons.photo_library),
            label: const Text('Chọn ảnh'),
          ),
        ),
      ],
    ),
    const SizedBox(height: 12),
    FilledButton(
      key: const Key('task-note-read'),
      onPressed: _busy || _photos.isEmpty ? null : _read,
      child: const Text('Đọc ghi chép'),
    ),
  ];

  List<Widget> _check(List<_Row> rows, ThemeData theme) {
    final count = rows.where((r) => r.use).length;
    return [
      Text(
        'Xem lại từng dòng: chữ viết tay rất dễ đọc nhầm. Bỏ tích dòng không muốn thêm.',
        style: theme.textTheme.bodyMedium,
      ),
      const SizedBox(height: 8),
      for (var i = 0; i < rows.length; i++)
        Card(
          key: ValueKey('task-note-row-$i'),
          child: Padding(
            padding: const EdgeInsets.all(8),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Checkbox(
                      value: rows[i].use,
                      onChanged: _busy
                          ? null
                          : (v) => setState(() => rows[i].use = v ?? false),
                    ),
                    Expanded(
                      child: TextField(
                        controller: rows[i].title,
                        maxLength: 200,
                        decoration: const InputDecoration(
                          counterText: '',
                          isDense: true,
                        ),
                      ),
                    ),
                    IconButton(
                      tooltip: 'Quan trọng',
                      onPressed: () => setState(
                        () => rows[i].important = !rows[i].important,
                      ),
                      icon: Icon(
                        rows[i].important
                            ? Icons.priority_high
                            : Icons.outlined_flag,
                        color: rows[i].important
                            ? theme.colorScheme.error
                            : null,
                      ),
                    ),
                  ],
                ),
                Wrap(
                  spacing: 8,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    const SizedBox(width: 8),
                    ActionChip(
                      avatar: const Icon(Icons.event, size: 18),
                      label: Text(
                        rows[i].date == null
                            ? 'Chưa có ngày'
                            : '${rows[i].date}${rows[i].time == null ? '' : ' ${rows[i].time}'}',
                      ),
                      onPressed: () => _pickDate(rows[i]),
                    ),
                    if (rows[i].date != null)
                      IconButton(
                        tooltip: 'Bỏ ngày',
                        onPressed: () => setState(() {
                          rows[i].date = null;
                          rows[i].time = null;
                        }),
                        icon: const Icon(Icons.event_busy, size: 18),
                      ),
                    DropdownButton<int>(
                      value:
                          [
                            0,
                            for (final m in widget.list.members) m.id,
                          ].contains(rows[i].assigneeId)
                          ? rows[i].assigneeId
                          : 0,
                      onChanged: (v) =>
                          setState(() => rows[i].assigneeId = v ?? 0),
                      items: [
                        const DropdownMenuItem(value: 0, child: Text('Cả hai')),
                        for (final m in widget.list.members)
                          DropdownMenuItem(value: m.id, child: Text(m.name)),
                      ],
                    ),
                  ],
                ),
                if (rows[i].flags.isNotEmpty)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(12, 4, 12, 4),
                    child: Text(
                      rows[i].flags.join(' · '),
                      style: theme.textTheme.bodySmall?.copyWith(
                        color: theme.colorScheme.tertiary,
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      const SizedBox(height: 8),
      FilledButton(
        key: const Key('task-note-save'),
        onPressed: _busy || count == 0 ? null : _save,
        child: Text('Thêm $count việc'),
      ),
      TextButton(
        onPressed: _busy
            ? null
            : () => setState(() {
                for (final r in rows) {
                  r.title.dispose();
                }
                _rows = null;
              }),
        child: const Text('Đọc lại'),
      ),
    ];
  }
}
