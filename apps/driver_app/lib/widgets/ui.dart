import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../core/theme.dart';
import '../data/models.dart';

String formatTime(DateTime t) => DateFormat.Hm().format(t.toLocal());

class SectionTitle extends StatelessWidget {
  final String text;
  const SectionTitle(this.text, {super.key});

  @override
  Widget build(BuildContext context) =>
      Padding(padding: const EdgeInsets.only(bottom: CgSpace.xs, top: CgSpace.xxs), child: Text(text, style: CgText.h3));
}

/// Tinted message box: icon + text, never colour alone.
class StatusBanner extends StatelessWidget {
  final String text;
  final Color bg;
  final Color fg;
  final IconData icon;
  final Color? border;

  const StatusBanner(this.text, this.bg, this.fg, this.icon, {this.border, super.key});
  const StatusBanner.error(this.text, {super.key})
      : bg = CgColors.errorSoft, fg = CgColors.errorText, icon = Icons.error_outline_rounded, border = CgColors.errorBorder;
  const StatusBanner.warning(this.text, {super.key})
      : bg = CgColors.warningSoft, fg = CgColors.warning, icon = Icons.warning_amber_rounded, border = CgColors.warningBorder;
  const StatusBanner.info(this.text, {super.key})
      : bg = CgColors.infoSoft, fg = CgColors.infoText, icon = Icons.info_outline_rounded, border = CgColors.infoBorder;
  const StatusBanner.success(this.text, {super.key})
      : bg = CgColors.successSoft, fg = CgColors.successText, icon = Icons.check_circle_rounded, border = CgColors.successBorder;

  @override
  Widget build(BuildContext context) => Container(
        margin: const EdgeInsets.only(bottom: CgSpace.sm),
        padding: const EdgeInsets.fromLTRB(14, 12, 14, 12),
        decoration: BoxDecoration(
          color: bg,
          borderRadius: BorderRadius.circular(CgRadius.md),
          border: Border.all(color: border ?? fg.withValues(alpha: 0.2)),
        ),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Padding(padding: const EdgeInsets.only(top: 1), child: Icon(icon, color: fg, size: 20)),
          const SizedBox(width: 10),
          Expanded(child: Text(text, style: TextStyle(color: fg, fontSize: 14, height: 1.45, fontWeight: FontWeight.w500))),
        ]),
      );
}

/// Pill with a dot and a word.
class StatusChip extends StatelessWidget {
  final String label;
  final Color fg;
  final Color bg;
  const StatusChip(this.label, this.fg, this.bg, {super.key});

  factory StatusChip.trip(TripState? s) => switch (s) {
        TripState.active => const StatusChip('Active', CgColors.successText, CgColors.successSoft),
        TripState.paused => const StatusChip('Paused', CgColors.warning, CgColors.warningSoft),
        TripState.completed => const StatusChip('Completed', CgColors.textMuted, CgColors.surface2),
        null => const StatusChip('Not started', CgColors.textMuted, CgColors.surface2),
      };

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
        decoration: BoxDecoration(
          color: bg,
          borderRadius: BorderRadius.circular(CgRadius.pill),
          border: Border.all(color: fg.withValues(alpha: 0.18)),
        ),
        child: Row(mainAxisSize: MainAxisSize.min, children: [
          Container(width: 8, height: 8, decoration: BoxDecoration(color: fg, shape: BoxShape.circle)),
          const SizedBox(width: 6),
          Flexible(
            child: Text(label,
                maxLines: 1, overflow: TextOverflow.ellipsis, style: TextStyle(color: fg, fontWeight: FontWeight.w600, fontSize: 12.5)),
          ),
        ]),
      );
}

/// Small count tile. Kept for call sites not yet on `CgKpi`.
class CountTile extends StatelessWidget {
  final String label;
  final int value;
  final IconData icon;
  final Color color;
  const CountTile(this.label, this.value, this.icon, this.color, {super.key});

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(vertical: CgSpace.sm, horizontal: CgSpace.xs),
        decoration: BoxDecoration(
          color: CgColors.card,
          borderRadius: BorderRadius.circular(CgRadius.lg),
          border: Border.all(color: CgColors.border),
          boxShadow: CgShadows.sm,
        ),
        child: Column(children: [
          Icon(icon, color: color, size: 20),
          const SizedBox(height: 4),
          Text('$value', style: CgText.metric.copyWith(fontSize: 22, color: color)),
          Text(label, textAlign: TextAlign.center, style: CgText.caption),
        ]),
      );
}
