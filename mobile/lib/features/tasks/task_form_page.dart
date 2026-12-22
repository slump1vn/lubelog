import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/generated/soitho_api.dart';
import '../../data/cached.dart';
import '../../data/task_providers.dart';
import '../../data/write_api.dart';
import '../../shared/dates.dart';
import '../../tasks/notifier.dart';
import '../../tasks/reminders.dart';
import '../../tasks/repeat_rule.dart';
import 'tasks_page.dart';

/// Opens the form over the tabs, for a new task or to change [task].
Future<void> openTaskForm(BuildContext context, TaskList list, Task? task) =>
    Navigator.of(context, rootNavigator: true).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => TaskFormPage(list: list, task: task),
      ),
    );

class TaskFormPage extends ConsumerStatefulWidget {
  const TaskFormPage({super.key, required this.list, this.task});

  final TaskList list;
  final Task? task;

  @override
  ConsumerState<TaskFormPage> createState() => _TaskFormPageState();
}

class _TaskFormPageState extends ConsumerState<TaskFormPage> {
  late final Task? _task = widget.task;
  late final _title = TextEditingController(text: _task?.title);
  late final _notes = TextEditingController(text: _task?.notes);
  late final RepeatChoice _oldRepeat = RepeatChoice.parse(_task?.repeat);
  late final _interval = TextEditingController(text: '${_oldRepeat.interval}');

  late String? _due = _task == null ? widget.list.today : _task.dueDate;
  late String? _time = _task?.dueTime;
  late int _assignee = _task?.assigneeId ?? 0;
  late final Set<int> _reminders = {
    ...?_task?.reminderMinutes,
    if (_task == null) 0,
  };
  late String _frequency = _oldRepeat.frequency;
  late final Set<String> _days = {..._oldRepeat.days};
  late String? _until = _oldRepeat.until;
  late bool _fromCompletion = _task?.repeatFromCompletion ?? false;
  late bool _important = _task?.important ?? false;
  late bool _hidden = _task?.hideFromHomeAssistant ?? false;

  /// One key per form, so pressing save again after a lost answer does not
  /// add the task twice.
  final _key = newIdempotencyKey();
  bool _saving = false;
  String? _error;

  @override
  void dispose() {
    _title.dispose();
    _notes.dispose();
    _interval.dispose();
    super.dispose();
  }

  Future<String?> _pickDay(String? current) async {
    final picked = await showDatePicker(
      context: context,
      initialDate: parseDay(current ?? _due ?? widget.list.today),
      firstDate: DateTime(2000),
      lastDate: DateTime(2100, 12, 31),
    );
    return picked == null ? null : isoDay(picked);
  }

  Future<void> _pickTime() async {
    final parts = (_time ?? '08:00').split(':').map(int.parse).toList();
    final picked = await showTimePicker(
      context: context,
      initialTime: TimeOfDay(hour: parts[0], minute: parts[1]),
    );
    if (picked == null) return;
    setState(
      () => _time =
          '${picked.hour.toString().padLeft(2, '0')}:'
          '${picked.minute.toString().padLeft(2, '0')}',
    );
  }

  TaskInput _input() {
    final due = _due;
    final repeats = due != null && _frequency.isNotEmpty;
    return TaskInput(
      title: _title.text.trim(),
      notes: _notes.text.trim(),
      assigneeId: _assignee,
      dueDate: due ?? '',
      dueTime: due == null ? '' : _time ?? '',
      important: _important,
      reminderMinutes: due == null ? [] : (_reminders.toList()..sort()),
      repeat: !repeats
          ? ''
          : RepeatChoice(
              frequency: _frequency,
              interval: int.tryParse(_interval.text) ?? 1,
              days: _days,
              monthDay: _oldRepeat.monthDay,
              until: _until,
            ).toRule(
              parseDay(due),
              dueChanged: due != _task?.dueDate,
              fromCompletion: _fromCompletion,
            ),
      repeatFromCompletion: repeats && _fromCompletion,
      hideFromHomeAssistant: _hidden,
    );
  }

  Future<void> _run(Future<void> Function(TasksNotifier) change) async {
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await change(ref.read(tasksProvider.notifier));
      if (mounted) Navigator.pop(context);
    } on Object catch (e) {
      if (!mounted) return;
      setState(() {
        _saving = false;
        _error = describeError(e);
      });
    }
  }

  Future<void> _save() async {
    if (_title.text.trim().isEmpty) {
      setState(() => _error = 'Nhập việc cần làm.');
      return;
    }
    final input = _input();
    final task = _task;
    await _run((tasks) async {
      if (task == null) {
        await tasks.add(input, idempotencyKey: _key);
      } else {
        await tasks.edit(task, input);
      }
      // The moment it makes sense to ask for the permission: a reminder was
      // just set.
      if (!mounted ||
          input.reminderMinutes!.isEmpty ||
          !remindsInApp(widget.list)) {
        return;
      }
      final access = await ref
          .read(reminderAccessProvider.future)
          .catchError((Object _) => ReminderAccess.exact);
      if (mounted && access == ReminderAccess.off) {
        await allowReminders(context, ref);
      }
    });
  }

  Future<void> _delete() async {
    final task = _task!;
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Xóa việc này?'),
        content: const Text('Việc nằm trong thùng rác 30 ngày.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            key: const Key('task-delete-confirm'),
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Xóa'),
          ),
        ],
      ),
    );
    if (ok == true) await _run((tasks) => tasks.delete(task.id));
  }

  static String _reminderLabel(int minutes) => switch (minutes) {
    0 => 'Đúng hạn',
    60 => 'Trước 1 giờ',
    1440 => 'Trước 1 ngày',
    10080 => 'Trước 1 tuần',
    _ when minutes % 1440 == 0 => 'Trước ${minutes ~/ 1440} ngày',
    _ when minutes % 60 == 0 => 'Trước ${minutes ~/ 60} giờ',
    _ => 'Trước $minutes phút',
  };

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final due = _due;
    final label = theme.textTheme.titleSmall;
    return Scaffold(
      appBar: AppBar(
        title: Text(_task == null ? 'Thêm việc' : 'Sửa việc'),
        actions: [
          if (_task != null)
            IconButton(
              key: const Key('task-delete'),
              tooltip: 'Xóa',
              onPressed: _saving ? null : _delete,
              icon: const Icon(Icons.delete_outline),
            ),
          TextButton(
            key: const Key('task-save'),
            onPressed: _saving ? null : _save,
            child: const Text('Lưu'),
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: Text(
                _error!,
                key: const Key('task-error'),
                style: TextStyle(color: theme.colorScheme.error),
              ),
            ),
          TextField(
            key: const Key('task-title'),
            controller: _title,
            autofocus: _task == null,
            maxLength: 200,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(
              labelText: 'Việc cần làm',
              counterText: '',
            ),
          ),
          const SizedBox(height: 16),
          Text('Người làm', style: label),
          Wrap(
            spacing: 8,
            children: [
              ChoiceChip(
                label: const Text('Cả hai'),
                selected: _assignee == 0,
                onSelected: (_) => setState(() => _assignee = 0),
              ),
              for (final m in widget.list.members)
                ChoiceChip(
                  key: ValueKey('task-assignee-${m.id}'),
                  label: Text(m.name),
                  selected: _assignee == m.id,
                  onSelected: (_) => setState(() => _assignee = m.id),
                ),
            ],
          ),
          const SizedBox(height: 16),
          Text('Hạn', style: label),
          Wrap(
            spacing: 8,
            children: [
              InputChip(
                key: const Key('task-due'),
                avatar: const Icon(Icons.event_outlined),
                label: Text(
                  due == null
                      ? 'Chọn ngày'
                      : dueDayLabel(due, widget.list.today),
                ),
                onPressed: () async {
                  final day = await _pickDay(due);
                  if (day != null) setState(() => _due = day);
                },
                onDeleted: due == null
                    ? null
                    : () => setState(() => _due = null),
                deleteButtonTooltipMessage: 'Bỏ ngày',
              ),
              if (due != null)
                InputChip(
                  key: const Key('task-time'),
                  avatar: const Icon(Icons.schedule),
                  label: Text(_time ?? 'Thêm giờ'),
                  onPressed: _pickTime,
                  onDeleted: _time == null
                      ? null
                      : () => setState(() => _time = null),
                  deleteButtonTooltipMessage: 'Bỏ giờ',
                ),
            ],
          ),
          if (due != null) ...[
            const SizedBox(height: 16),
            Text('Nhắc', style: label),
            Wrap(
              spacing: 8,
              children: [
                for (final m in ({
                  0,
                  60,
                  1440,
                  10080,
                  ..._reminders,
                }.toList()..sort()))
                  FilterChip(
                    key: ValueKey('task-remind-$m'),
                    label: Text(_reminderLabel(m)),
                    selected: _reminders.contains(m),
                    onSelected: (on) => setState(
                      () => on ? _reminders.add(m) : _reminders.remove(m),
                    ),
                  ),
              ],
            ),
            if (_time == null && _reminders.isNotEmpty)
              Text(
                'Không có giờ thì tính từ 8:00 sáng.',
                style: theme.textTheme.bodySmall,
              ),
            const SizedBox(height: 16),
            ..._repeatFields(label),
          ],
          const SizedBox(height: 16),
          TextField(
            key: const Key('task-notes'),
            controller: _notes,
            maxLength: 2000,
            minLines: 2,
            maxLines: 6,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(
              labelText: 'Ghi chú',
              counterText: '',
            ),
          ),
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('Quan trọng'),
            value: _important,
            onChanged: (v) => setState(() => _important = v),
          ),
          SwitchListTile(
            key: const Key('task-hidden'),
            contentPadding: EdgeInsets.zero,
            title: const Text('Không hiện trên Home Assistant'),
            subtitle: const Text(
              'Ví dụ việc không muốn khách thấy trên tablet',
            ),
            value: _hidden,
            onChanged: (v) => setState(() => _hidden = v),
          ),
        ],
      ),
    );
  }

  List<Widget> _repeatFields(TextStyle? label) => [
    Text('Lặp lại', style: label),
    Wrap(
      spacing: 8,
      children: [
        for (final (code, name) in const [
          ('', 'Không'),
          ('DAILY', 'Ngày'),
          ('WEEKLY', 'Tuần'),
          ('MONTHLY', 'Tháng'),
          ('YEARLY', 'Năm'),
        ])
          ChoiceChip(
            key: ValueKey('task-repeat-$code'),
            label: Text(name),
            selected: _frequency == code,
            onSelected: (_) => setState(() => _frequency = code),
          ),
      ],
    ),
    if (_frequency.isNotEmpty) ...[
      Row(
        children: [
          const Text('Cứ mỗi'),
          const SizedBox(width: 12),
          SizedBox(
            width: 64,
            child: TextField(
              key: const Key('task-interval'),
              controller: _interval,
              textAlign: TextAlign.center,
              keyboardType: TextInputType.number,
              inputFormatters: [
                FilteringTextInputFormatter.digitsOnly,
                LengthLimitingTextInputFormatter(3),
              ],
            ),
          ),
          const SizedBox(width: 12),
          Text(switch (_frequency) {
            'DAILY' => 'ngày',
            'WEEKLY' => 'tuần',
            'MONTHLY' => 'tháng',
            _ => 'năm',
          }),
        ],
      ),
      if (_frequency == 'WEEKLY' && !_fromCompletion)
        Padding(
          padding: const EdgeInsets.only(top: 8),
          child: Wrap(
            spacing: 4,
            children: [
              for (final (i, code) in RepeatChoice.dayCodes.indexed)
                FilterChip(
                  key: ValueKey('task-day-$code'),
                  showCheckmark: false,
                  label: Text(weekdayShort(i + 1)),
                  selected: _days.contains(code),
                  onSelected: (on) =>
                      setState(() => on ? _days.add(code) : _days.remove(code)),
                ),
            ],
          ),
        ),
      SwitchListTile(
        key: const Key('task-from-completion'),
        contentPadding: EdgeInsets.zero,
        title: const Text('Tính từ ngày làm gần nhất'),
        subtitle: const Text('Ví dụ thay lõi lọc nước'),
        value: _fromCompletion,
        onChanged: (v) => setState(() => _fromCompletion = v),
      ),
      Align(
        alignment: Alignment.centerLeft,
        child: InputChip(
          avatar: const Icon(Icons.event_busy_outlined),
          label: Text(
            _until == null
                ? 'Không có ngày kết thúc'
                : 'Đến ${dueDayLabel(_until!, widget.list.today)}',
          ),
          onPressed: () async {
            final day = await _pickDay(_until);
            if (day != null) setState(() => _until = day);
          },
          onDeleted: _until == null
              ? null
              : () => setState(() => _until = null),
          deleteButtonTooltipMessage: 'Bỏ ngày kết thúc',
        ),
      ),
    ],
  ];
}
