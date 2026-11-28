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
      Padding(padding: const EdgeInsets.only(bottom: 8, top: 4), child: Text(text, style: Theme.of(context).textTheme.titleMedium));
}

class StatusBanner extends StatelessWidget {
  final String text;
  final Color bg;
  final Color fg;
  final IconData icon;

  const StatusBanner(this.text, this.bg, this.fg, this.icon, {super.key});
  const StatusBanner.error(this.text, {super.key}) : bg = CgColors.dangerSoft, fg = CgColors.danger, icon = Icons.error_outline;
  const StatusBanner.warning(this.text, {super.key}) : bg = CgColors.warningSoft, fg = CgColors.warning, icon = Icons.warning_amber_rounded;
  const StatusBanner.info(this.text, {super.key}) : bg = CgColors.infoSoft, fg = CgColors.info, icon = Icons.info_outline;
  const StatusBanner.success(this.text, {super.key}) : bg = CgColors.successSoft, fg = CgColors.success, icon = Icons.check_circle;

  @override
  Widget build(BuildContext context) => Container(
        margin: const EdgeInsets.only(bottom: 12),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(12)),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Icon(icon, color: fg),
          const SizedBox(width: 10),
          Expanded(child: Text(text, style: TextStyle(color: fg))),
        ]),
      );
}

class StatusChip extends StatelessWidget {
  final String label;
  final Color fg;
  final Color bg;
  const StatusChip(this.label, this.fg, this.bg, {super.key});

  factory StatusChip.trip(TripState? s) => switch (s) {
        TripState.active => const StatusChip('Active', CgColors.success, CgColors.successSoft),
        TripState.paused => const StatusChip('Paused', CgColors.warning, CgColors.warningSoft),
        TripState.completed => const StatusChip('Completed', CgColors.textMuted, CgColors.background),
        null => const StatusChip('Not started', CgColors.textMuted, CgColors.background),
      };

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
        decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(20)),
        child: Row(mainAxisSize: MainAxisSize.min, children: [
          Container(width: 8, height: 8, decoration: BoxDecoration(color: fg, shape: BoxShape.circle)),
          const SizedBox(width: 6),
          Text(label, style: TextStyle(color: fg, fontWeight: FontWeight.w600, fontSize: 13)),
        ]),
      );
}

class CountTile extends StatelessWidget {
  final String label;
  final int value;
  final IconData icon;
  final Color color;
  const CountTile(this.label, this.value, this.icon, this.color, {super.key});

  @override
  Widget build(BuildContext context) => Card(
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 12, horizontal: 8),
          child: Column(children: [
            Icon(icon, color: color, size: 20),
            const SizedBox(height: 4),
            Text('$value', style: TextStyle(fontSize: 22, fontWeight: FontWeight.w700, color: color)),
            Text(label, textAlign: TextAlign.center, style: const TextStyle(fontSize: 11, color: CgColors.textMuted)),
          ]),
        ),
      );
}
