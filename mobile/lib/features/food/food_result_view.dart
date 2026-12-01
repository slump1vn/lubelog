import 'package:flutter/material.dart';

import '../../api/generated/soitho_api.dart';
import '../../shared/issues.dart';

const _allergenNames = <String, String>{
  'gluten': 'Ngũ cốc chứa gluten',
  'crustaceans': 'Giáp xác',
  'eggs': 'Trứng',
  'fish': 'Cá',
  'peanuts': 'Đậu phộng (lạc)',
  'soy': 'Đậu nành',
  'milk': 'Sữa',
  'nuts': 'Các loại hạt cây',
  'celery': 'Cần tây',
  'mustard': 'Mù tạt',
  'sesame': 'Mè (vừng)',
  'sulphites': 'Sulfit',
  'lupin': 'Đậu lupin',
  'molluscs': 'Nhuyễn thể',
};

String nutrientName(String key) => switch (key) {
  'fat' => 'Chất béo',
  'saturates' => 'Chất béo bão hòa',
  'sugars' => 'Đường',
  'salt' => 'Muối',
  _ => key,
};

String _number(num v) {
  final s = v.toStringAsFixed(v == v.roundToDouble() ? 0 : 1);
  return s.replaceAll('.', ',');
}

/// The rating of one label: UK FSA traffic lights, WHO daily limits,
/// additives and allergens. Same rules and wording as the website.
class FoodResultView extends StatelessWidget {
  const FoodResultView({
    super.key,
    required this.reading,
    required this.analysis,
  });

  final FoodLabelReading? reading;
  final FoodLabelAnalysis analysis;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final quiet = theme.textTheme.bodySmall?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    final ratings = analysis.ratings ?? const [];
    final issues = analysis.issues ?? const [];
    final flags = analysis.flags ?? const [];
    final additives = analysis.additives ?? const [];
    final allergens = analysis.allergens ?? const [];
    final personal = analysis.personal ?? const [];
    final original = reading?.productName ?? '';
    final title = [
      reading?.productNameVi ?? '',
      reading?.onlineName ?? '',
      original,
    ].firstWhere((x) => x.isNotEmpty, orElse: () => '');
    final ingredientsVi = reading?.ingredientsVi ?? '';
    final descriptionVi = reading?.descriptionVi ?? '';
    final onlineName = reading?.onlineName ?? '';
    final translated =
        (reading?.productNameVi ?? '').isNotEmpty ||
        ingredientsVi.isNotEmpty ||
        descriptionVi.isNotEmpty;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (title.isNotEmpty) Text(title, style: theme.textTheme.titleLarge),
        if (original.isNotEmpty && original != title)
          Text('Tên trên nhãn: $original', style: quiet),
        if (onlineName.isNotEmpty)
          Text('Tên trên Open Food Facts: $onlineName', style: quiet),
        if (descriptionVi.isNotEmpty)
          Padding(
            padding: const EdgeInsets.only(top: 4),
            child: Text(descriptionVi),
          ),
        if (ingredientsVi.isNotEmpty)
          ExpansionTile(
            tilePadding: EdgeInsets.zero,
            title: const Text('Thành phần (tiếng Việt)'),
            children: [
              Align(
                alignment: Alignment.centerLeft,
                child: Text(ingredientsVi),
              ),
            ],
          ),
        if (translated)
          Text(
            'Bản dịch do AI ở nhà làm. Nếu có dị ứng, hãy đọc lại nhãn gốc.',
            style: quiet,
          ),
        if (issues.isNotEmpty)
          Card(
            color: theme.colorScheme.errorContainer,
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Text(
                    'Vài con số có vẻ chưa đúng, anh chị so lại với nhãn:',
                  ),
                  for (final i in issues) Text('• ${translateMessage(i)}'),
                ],
              ),
            ),
          ),
        if (analysis.energyKcalPer100 != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(
              'Năng lượng: ${_number(analysis.energyKcalPer100!)} kcal / 100 ${reading?.kind?.toJson() == 'Drink' ? 'ml' : 'g'}',
            ),
          ),
        if (ratings.isEmpty && analysis.hasNutrition != true)
          const Padding(
            padding: EdgeInsets.only(top: 8),
            child: Text(
              'Không có số liệu dinh dưỡng để chấm điểm, chỉ kiểm tra thành phần.',
            ),
          ),
        for (final r in ratings) _RatingTile(r),
        if (ratings.isNotEmpty)
          Text(
            'Màu theo ngưỡng của Cơ quan Tiêu chuẩn Thực phẩm Anh (FSA). Giới hạn mỗi ngày theo WHO, cho người lớn ăn 2000 kcal.',
            style: quiet,
          ),
        if (personal.isNotEmpty) ...[
          const SizedBox(height: 16),
          Text('Với gia đình anh chị', style: theme.textTheme.titleMedium),
          for (final p in personal)
            _PersonCard(p, drink: reading?.kind?.toJson() == 'Drink'),
          Text(
            'BMI theo ngưỡng cho người châu Á (WHO 2004). Nhu cầu năng lượng: công thức Mifflin-St Jeor nhân mức vận động (FAO/WHO/UNU 2004). Giới hạn riêng: chất béo 30%, chất béo bão hòa 10%, đường 10% năng lượng đó, muối 5 g (WHO).',
            style: quiet,
          ),
        ] else if (analysis.hasNutrition == true)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(
              'Nhập chiều cao, cân nặng ở mục Sức khỏe gia đình (biểu tượng người trên trang Nhãn thực phẩm) để xem khuyến cáo cho từng người.',
              style: quiet,
            ),
          ),
        if (flags.isNotEmpty) ...[
          const SizedBox(height: 16),
          Text('Lưu ý về thành phần', style: theme.textTheme.titleMedium),
          for (final f in flags) _NoteText(f),
        ],
        const SizedBox(height: 16),
        Text('Phụ gia', style: theme.textTheme.titleMedium),
        if (additives.isEmpty)
          const Text('Không thấy mã hay tên phụ gia trong thành phần.')
        else
          for (final a in additives)
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: Text(
                '${a.code ?? ''} ${a.nameVi ?? a.nameEn ?? ''}'.trim(),
              ),
              subtitle: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if ((a.class2 ?? '').isNotEmpty) Text(a.class2!),
                  if (a.known == false)
                    const Text('Không có trong bảng tham chiếu'),
                  for (final n in a.notes ?? const <FoodNote>[]) _NoteText(n),
                ],
              ),
            ),
        const SizedBox(height: 16),
        Text('Chất gây dị ứng trên nhãn', style: theme.textTheme.titleMedium),
        if (allergens.isEmpty)
          const Text('Không tìm thấy.')
        else
          for (final a in allergens)
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: Icon(
                a.inProfile == true ? Icons.warning_amber : Icons.info_outline,
                color: a.inProfile == true ? theme.colorScheme.error : null,
              ),
              title: Text(_allergenNames[a.group] ?? a.group ?? ''),
              subtitle: Text(
                [
                  if (a.mayContain == true) 'có thể chứa',
                  if ((a.matched ?? '').isNotEmpty) '"${a.matched}"',
                  if (a.inProfile == true) 'có trong hồ sơ dị ứng của anh chị',
                ].join(' · '),
              ),
            ),
        Text(
          'Tìm bằng cách so chữ trong phần thành phần. Nếu dị ứng nặng, luôn đọc lại nhãn gốc.',
          style: quiet,
        ),
        const SizedBox(height: 16),
        Text(
          'Đây là thông tin dinh dưỡng chung, không phải lời khuyên y tế, và không nói sản phẩm có an toàn với anh chị hay không. Nếu có bệnh, dị ứng hoặc chế độ ăn riêng, hãy hỏi bác sĩ hoặc chuyên gia dinh dưỡng.',
          style: quiet,
        ),
      ],
    );
  }
}

class _NoteText extends StatelessWidget {
  const _NoteText(this.note);
  final FoodNote note;

  @override
  Widget build(BuildContext context) {
    final caution = note.level?.toJson() == 'Caution';
    final text = note.textVi ?? note.textEn ?? '';
    final source = (note.sourceName ?? '').isEmpty
        ? ''
        : ' (${note.sourceName})';
    return Padding(
      padding: const EdgeInsets.only(top: 4),
      child: Text(
        '${caution ? '⚠ ' : ''}$text$source',
        style: caution
            ? TextStyle(color: Theme.of(context).colorScheme.error)
            : null,
      ),
    );
  }
}

class _RatingTile extends StatelessWidget {
  const _RatingTile(this.r);
  final NutrientRating r;

  @override
  Widget build(BuildContext context) {
    final light = r.light?.toJson() ?? 'Unknown';
    final (color, label) = switch (light) {
      'Green' => (const Color(0xFF2E7D32), 'Thấp'),
      'Amber' => (const Color(0xFFF9A825), 'Trung bình'),
      'Red' => (const Color(0xFFC62828), 'Cao'),
      _ => (Colors.grey, 'Không có trên nhãn'),
    };
    final name = nutrientName(r.nutrient?.toJson() ?? '');
    final per100 = r.per100 == null ? '' : '${_number(r.per100!)} g / 100';
    final daily = r.percentOfDailyLimit == null
        ? ''
        : ' · 1 khẩu phần = ${_number(r.percentOfDailyLimit!)}% giới hạn/ngày';
    return ListTile(
      key: ValueKey('rating-${r.nutrient?.toJson()}'),
      contentPadding: EdgeInsets.zero,
      leading: CircleAvatar(radius: 10, backgroundColor: color),
      title: Text(
        '$name: $label${r.redByPortion == true ? ' (khẩu phần lớn)' : ''}',
      ),
      subtitle: Text('$per100$daily'),
    );
  }
}

String _bmiWord(String key) => switch (key) {
  'underweight' => 'thiếu cân',
  'normal' => 'bình thường',
  'overweight' => 'thừa cân',
  'obese' => 'béo phì',
  _ => key,
};

class _PersonCard extends StatelessWidget {
  const _PersonCard(this.p, {required this.drink});
  final FoodMemberAdvice p;
  final bool drink;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final quiet = theme.textTheme.bodySmall?.copyWith(
      color: theme.colorScheme.onSurfaceVariant,
    );
    final shares = p.shares ?? const <FoodLimitShare>[];
    final unit = drink ? 'ml' : 'g';
    final portion = p.portionIs100 == true
        ? 'Trên 100 $unit'
        : (p.portionSize ?? 0) == 100 && p.portionIs100 != true
        ? 'Một khẩu phần'
        : 'Một khẩu phần (${_number(p.portionSize ?? 0)} $unit)';
    return Card(
      key: ValueKey('person-${p.name}'),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(p.name ?? '', style: theme.textTheme.titleSmall),
            Text(
              'BMI ${_number(p.bmi ?? 0)} (${_bmiWord(p.bmiClass?.toJson() ?? '')}) · khoảng ${_number(p.energyNeedKcal ?? 0)} kcal/ngày${p.ageAssumed == true ? ' · tạm tính 35 tuổi' : ''}',
              style: quiet,
            ),
            if (shares.isNotEmpty) ...[
              const SizedBox(height: 6),
              Text('$portion:'),
              for (final sh in shares) _ShareBar(sh),
              if (p.maxPortionsPerDay != null)
                Text(
                  'Tối đa khoảng ${_number(p.maxPortionsPerDay!)} phần mỗi ngày là chạm một giới hạn, nếu chỉ tính riêng sản phẩm này.',
                  style: quiet,
                ),
            ],
            for (final n in p.notes ?? const <FoodNote>[]) _NoteText(n),
          ],
        ),
      ),
    );
  }
}

class _ShareBar extends StatelessWidget {
  const _ShareBar(this.share);
  final FoodLimitShare share;

  @override
  Widget build(BuildContext context) {
    final key = share.nutrient?.toJson() ?? '';
    final percent = (share.percent ?? 0).toDouble();
    final color = key == 'energy'
        ? Colors.blueGrey
        : percent >= 50
        ? const Color(0xFFC62828)
        : percent >= 30
        ? const Color(0xFFF9A825)
        : const Color(0xFF2E7D32);
    return Padding(
      padding: const EdgeInsets.only(top: 4),
      child: Row(
        children: [
          SizedBox(
            width: 120,
            child: Text(key == 'energy' ? 'Năng lượng' : nutrientName(key)),
          ),
          Expanded(
            child: LinearProgressIndicator(
              value: (percent / 100).clamp(0, 1),
              color: color,
              minHeight: 6,
            ),
          ),
          SizedBox(
            width: 48,
            child: Text('${_number(percent)}%', textAlign: TextAlign.end),
          ),
        ],
      ),
    );
  }
}
