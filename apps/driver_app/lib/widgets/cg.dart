import 'package:flutter/material.dart';
import '../core/theme.dart';

// Guardian-app components, same names and looks, for the driver app. Guardian-only parts (safety status,
// pickup badge, async loader, timeline, segment control) are left out.

/// Tone shared by KPI icons, alerts and timeline markers.
enum CgTone { primary, success, warning, danger, info, neutral }

class CgToneColors {
  final Color fg;
  final Color soft;
  final Color border;
  const CgToneColors(this.fg, this.soft, this.border);

  static CgToneColors of(CgTone t) => switch (t) {
        CgTone.primary => const CgToneColors(CgColors.primaryDeep, CgColors.primarySoft, CgColors.primaryBorder),
        CgTone.success => const CgToneColors(CgColors.successText, CgColors.successSoft, CgColors.successBorder),
        CgTone.warning => const CgToneColors(CgColors.warning, CgColors.warningSoft, CgColors.warningBorder),
        CgTone.danger => const CgToneColors(CgColors.errorText, CgColors.errorSoft, CgColors.errorBorder),
        CgTone.info => const CgToneColors(CgColors.infoText, CgColors.infoSoft, CgColors.infoBorder),
        CgTone.neutral => const CgToneColors(CgColors.textMuted, CgColors.surface2, CgColors.border),
      };
}

/// Status line with a live dot: a label above a coloured headline.
class CgStatusPill extends StatelessWidget {
  final CgTone tone;
  final String label;
  final String headline;
  const CgStatusPill({required this.tone, required this.label, required this.headline, super.key});

  @override
  Widget build(BuildContext context) {
    final c = CgToneColors.of(tone);
    return Container(
      padding: const EdgeInsets.fromLTRB(12, 8, 14, 8),
      decoration: BoxDecoration(color: c.soft, borderRadius: BorderRadius.circular(CgRadius.md), border: Border.all(color: c.border)),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          _Pulse(color: tone == CgTone.success ? CgColors.success : c.fg),
          const SizedBox(width: 10),
          Flexible(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: CgText.caption),
                Text(headline, style: TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700, color: c.fg)),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _Pulse extends StatefulWidget {
  final Color color;
  const _Pulse({required this.color});
  @override
  State<_Pulse> createState() => _PulseState();
}

class _PulseState extends State<_Pulse> with SingleTickerProviderStateMixin {
  late final AnimationController _c = AnimationController(vsync: this, duration: const Duration(milliseconds: 2200));

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (MediaQuery.maybeDisableAnimationsOf(context) ?? false) {
      _c.stop();
    } else if (!_c.isAnimating) {
      _c.repeat();
    }
  }

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
        animation: _c,
        builder: (context, _) => Container(
          width: 9,
          height: 9,
          decoration: BoxDecoration(
            color: widget.color,
            shape: BoxShape.circle,
            boxShadow: [BoxShadow(color: widget.color.withValues(alpha: 0.35 * (1 - _c.value)), spreadRadius: 6 * _c.value)],
          ),
        ),
      );
}

/// KPI tile: label, tinted icon, big number with unit, and a note.
class CgKpi extends StatelessWidget {
  final String label;
  final String value;
  final String? unit;
  final String? note;
  final IconData icon;
  final CgTone tone;
  final VoidCallback? onTap;
  const CgKpi({
    required this.label,
    required this.value,
    required this.icon,
    this.unit,
    this.note,
    this.tone = CgTone.primary,
    this.onTap,
    super.key,
  });

  @override
  Widget build(BuildContext context) {
    final c = CgToneColors.of(tone);
    return CgPressable(
      onTap: onTap,
      child: CgGlass(
        padding: const EdgeInsets.all(CgSpace.md),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(child: Text(label, maxLines: 2, overflow: TextOverflow.ellipsis, style: CgText.caption)),
                const SizedBox(width: CgSpace.xs),
                CgIconTile(icon: icon, color: c.fg, background: c.soft, size: 30),
              ],
            ),
            const SizedBox(height: CgSpace.xs),
            Text.rich(
              TextSpan(children: [
                TextSpan(text: value, style: CgText.metric),
                if (unit != null) TextSpan(text: ' $unit', style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w500, color: CgColors.textMuted)),
              ]),
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
            ),
            const SizedBox(height: 2),
            // The note line is always reserved so tiles in one row keep the same height.
            Text(note ?? ' ', maxLines: 2, overflow: TextOverflow.ellipsis, style: CgText.caption.copyWith(fontWeight: FontWeight.w400)),
          ],
        ),
      ),
    );
  }
}

/// KPI grid: two columns on narrow widths, four when there is room.
class CgKpiGrid extends StatelessWidget {
  final List<Widget> children;
  const CgKpiGrid({required this.children, super.key});

  @override
  Widget build(BuildContext context) => LayoutBuilder(
        builder: (context, c) {
          final columns = c.maxWidth >= 680 ? (children.length >= 4 ? 4 : children.length) : 2;
          const gap = CgSpace.sm;
          final w = (c.maxWidth - gap * (columns - 1)) / columns;
          return Wrap(
            spacing: gap,
            runSpacing: gap,
            children: [for (final k in children) SizedBox(width: w, child: k)],
          );
        },
      );
}

/// Card with optional head (title, subtitle, trailing), body and foot.
class CgCard extends StatelessWidget {
  final String? title;
  final String? subtitle;
  final Widget? trailing;
  final Widget child;
  final Widget? foot;
  final EdgeInsetsGeometry padding;
  final double bottomSpacing;
  const CgCard({
    required this.child,
    this.title,
    this.subtitle,
    this.trailing,
    this.foot,
    this.padding = const EdgeInsets.all(CgSpace.md),
    this.bottomSpacing = CgSpace.md,
    super.key,
  });

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: bottomSpacing),
        child: CgGlass(
          padding: EdgeInsets.zero,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (title != null)
                Container(
                  constraints: const BoxConstraints(minHeight: 52),
                  padding: const EdgeInsets.fromLTRB(CgSpace.md, CgSpace.sm, CgSpace.sm, CgSpace.sm),
                  decoration: const BoxDecoration(border: Border(bottom: BorderSide(color: CgColors.border))),
                  child: Row(
                    children: [
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(title!, style: CgText.h3),
                            if (subtitle != null) ...[
                              const SizedBox(height: 1),
                              Text(subtitle!, style: CgText.caption.copyWith(fontWeight: FontWeight.w400)),
                            ],
                          ],
                        ),
                      ),
                      ?trailing,
                    ],
                  ),
                ),
              Padding(padding: padding, child: child),
              if (foot != null)
                Container(
                  padding: const EdgeInsets.fromLTRB(CgSpace.xs, 6, CgSpace.xs, 6),
                  decoration: const BoxDecoration(
                    color: CgColors.surface2,
                    border: Border(top: BorderSide(color: CgColors.border)),
                    borderRadius: BorderRadius.vertical(bottom: Radius.circular(CgRadius.lg)),
                  ),
                  child: foot!,
                ),
            ],
          ),
        ),
      );
}

/// Definition list: muted label column, value column. Narrow widths stack label over value.
class CgDefList extends StatelessWidget {
  final List<(String, Widget)> rows;
  const CgDefList(this.rows, {super.key});

  /// Convenience for plain text values; null or empty shows a dash.
  static (String, Widget) text(String label, String? value) => (
        label,
        Text(value == null || value.isEmpty ? '—' : value, style: CgText.bodyStrong),
      );

  @override
  Widget build(BuildContext context) => LayoutBuilder(
        builder: (context, c) {
          final labelWidth = c.maxWidth >= 460 ? 160.0 : 116.0;
          return Column(
            children: [
              for (var i = 0; i < rows.length; i++)
                Container(
                  padding: EdgeInsets.only(top: i == 0 ? 0 : 10, bottom: i == rows.length - 1 ? 0 : 10),
                  decoration: BoxDecoration(
                    border: i == rows.length - 1 ? null : const Border(bottom: BorderSide(color: CgColors.surface2)),
                  ),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      SizedBox(width: labelWidth, child: Text(rows[i].$1, style: CgText.small.copyWith(height: 1.55))),
                      Expanded(child: Align(alignment: Alignment.centerLeft, child: rows[i].$2)),
                    ],
                  ),
                ),
            ],
          );
        },
      );
}

/// Tinted message box with icon, title and body.
class CgAlert extends StatelessWidget {
  final CgTone tone;
  final String title;
  final String? message;
  final IconData? icon;
  final Widget? action;
  const CgAlert({required this.tone, required this.title, this.message, this.icon, this.action, super.key});

  @override
  Widget build(BuildContext context) {
    final c = CgToneColors.of(tone);
    final i = icon ??
        switch (tone) {
          CgTone.success => Icons.check_circle_rounded,
          CgTone.warning => Icons.warning_amber_rounded,
          CgTone.danger => Icons.error_outline_rounded,
          _ => Icons.info_outline_rounded,
        };
    return Container(
      margin: const EdgeInsets.only(bottom: CgSpace.md),
      padding: const EdgeInsets.fromLTRB(14, 12, 14, 12),
      decoration: BoxDecoration(color: c.soft, borderRadius: BorderRadius.circular(CgRadius.md), border: Border.all(color: c.border)),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Padding(padding: const EdgeInsets.only(top: 1), child: Icon(i, color: c.fg, size: 19)),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5, color: c.fg, height: 1.4)),
                if (message != null && message!.isNotEmpty) ...[
                  const SizedBox(height: 2),
                  Text(message!, style: const TextStyle(fontSize: 13, color: CgColors.text2, height: 1.45)),
                ],
                if (action != null) ...[const SizedBox(height: 6), action!],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// A list row inside a card: leading, title/subtitle, trailing; hover highlight when tappable.
class CgRow extends StatelessWidget {
  final Widget? leading;
  final String title;
  final String? subtitle;
  final Widget? trailing;
  final VoidCallback? onTap;
  final bool divider;
  const CgRow({required this.title, this.leading, this.subtitle, this.trailing, this.onTap, this.divider = true, super.key});

  @override
  Widget build(BuildContext context) => InkWell(
        onTap: onTap,
        hoverColor: CgColors.surface2.withValues(alpha: 0.6),
        child: Container(
          padding: const EdgeInsets.symmetric(vertical: 12),
          decoration: BoxDecoration(border: divider ? const Border(bottom: BorderSide(color: CgColors.border)) : null),
          child: Row(
            children: [
              if (leading != null) ...[leading!, const SizedBox(width: CgSpace.sm)],
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(title, style: CgText.bodyStrong),
                    if (subtitle != null) ...[
                      const SizedBox(height: 2),
                      Text(subtitle!, style: const TextStyle(fontSize: 12.5, color: CgColors.textMuted, height: 1.4)),
                    ],
                  ],
                ),
              ),
              if (trailing != null) ...[const SizedBox(width: CgSpace.xs), trailing!],
              if (onTap != null) const Padding(padding: EdgeInsets.only(left: 4), child: Icon(Icons.chevron_right_rounded, color: CgColors.textMuted2, size: 20)),
            ],
          ),
        ),
      );
}

/// A surface: white, hairline border, soft shadow. [strong] adds a slightly stronger lift (used for
/// floating panels such as the sign-in card). [gradient] is honoured for the rare tinted panel.
class CgGlass extends StatelessWidget {
  final Widget child;
  final EdgeInsetsGeometry padding;
  final double radius;
  final bool blur; // kept for call-site compatibility; surfaces are opaque, nothing to blur
  final bool strong;
  final Gradient? gradient;
  final Color? color;
  final Color? borderColor;
  final List<BoxShadow>? shadow;

  const CgGlass({
    required this.child,
    this.padding = const EdgeInsets.all(CgSpace.md),
    this.radius = CgRadius.lg,
    this.blur = false,
    this.strong = false,
    this.gradient,
    this.color,
    this.borderColor,
    this.shadow,
    super.key,
  });

  @override
  Widget build(BuildContext context) => Container(
        padding: padding,
        decoration: BoxDecoration(
          color: gradient == null ? (color ?? CgColors.card) : null,
          gradient: gradient,
          borderRadius: BorderRadius.circular(radius),
          border: Border.all(color: borderColor ?? CgColors.border),
          boxShadow: shadow ?? (strong ? CgShadows.md : CgShadows.sm),
        ),
        child: child,
      );
}

/// Tappable wrapper for custom cards: ink ripple, pointer cursor, and a gentle lift on hover (desktop).
class CgPressable extends StatefulWidget {
  final Widget child;
  final VoidCallback? onTap;
  final double radius;
  const CgPressable({required this.child, this.onTap, this.radius = CgRadius.lg, super.key});

  @override
  State<CgPressable> createState() => _CgPressableState();
}

class _CgPressableState extends State<CgPressable> {
  bool _hover = false;

  @override
  Widget build(BuildContext context) {
    if (widget.onTap == null) return widget.child;
    final r = BorderRadius.circular(widget.radius);
    return MouseRegion(
      onEnter: (_) => setState(() => _hover = true),
      onExit: (_) => setState(() => _hover = false),
      child: AnimatedContainer(
        duration: CgMotion.fast,
        curve: CgMotion.ease,
        transform: Matrix4.translationValues(0, _hover ? -1 : 0, 0),
        decoration: BoxDecoration(borderRadius: r, boxShadow: _hover ? CgShadows.md : CgShadows.none),
        child: Material(
          type: MaterialType.transparency,
          child: InkWell(
            borderRadius: r,
            onTap: widget.onTap,
            splashColor: CgColors.primary.withValues(alpha: 0.06),
            highlightColor: CgColors.primary.withValues(alpha: 0.03),
            hoverColor: Colors.transparent,
            child: widget.child,
          ),
        ),
      ),
    );
  }
}

/// Fades its child in once, after [index] × 40 ms — a light cascade for a screen's first build.
class CgFadeIn extends StatefulWidget {
  final Widget child;
  final int index;
  final double offset;
  const CgFadeIn({required this.child, this.index = 0, this.offset = 6, super.key});

  @override
  State<CgFadeIn> createState() => _CgFadeInState();
}

class _CgFadeInState extends State<CgFadeIn> with SingleTickerProviderStateMixin {
  late final AnimationController _c = AnimationController(vsync: this, duration: CgMotion.slow);
  late final Animation<double> _a = CurvedAnimation(parent: _c, curve: CgMotion.ease);

  @override
  void initState() {
    super.initState();
    final delay = Duration(milliseconds: 40 * widget.index.clamp(0, 6));
    Future.delayed(delay, () {
      if (mounted) _c.forward();
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (MediaQuery.maybeDisableAnimationsOf(context) ?? false) _c.value = 1;
  }

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => FadeTransition(
        opacity: _a,
        child: AnimatedBuilder(
          animation: _a,
          builder: (context, child) => Transform.translate(offset: Offset(0, widget.offset * (1 - _a.value)), child: child),
          child: widget.child,
        ),
      );
}

/// The ChildGuard mark: a white shield on brand blue.
class CgBrandMark extends StatelessWidget {
  final double size;
  final bool onDark;
  const CgBrandMark({this.size = 40, this.onDark = false, super.key});

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        decoration: BoxDecoration(
          gradient: onDark ? null : CgColors.brandGradient,
          color: onDark ? Colors.white.withValues(alpha: 0.14) : null,
          borderRadius: BorderRadius.circular(size * 0.28),
          border: onDark ? Border.all(color: Colors.white.withValues(alpha: 0.22)) : null,
        ),
        child: Icon(Icons.shield_rounded, color: Colors.white, size: size * 0.55),
      );
}

/// Brand mark plus the product name, for headers and the sidebar.
class CgBrandLockup extends StatelessWidget {
  final double markSize;
  final String? caption;
  final bool onDark;
  const CgBrandLockup({this.markSize = 34, this.caption, this.onDark = false, super.key});

  @override
  Widget build(BuildContext context) => Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          CgBrandMark(size: markSize, onDark: onDark),
          const SizedBox(width: 10),
          Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('ChildGuard',
                  style: TextStyle(
                      fontSize: 16.5, fontWeight: FontWeight.w700, letterSpacing: -0.3, color: onDark ? Colors.white : CgColors.text)),
              if (caption != null)
                Text(caption!,
                    style: TextStyle(fontSize: 11.5, fontWeight: FontWeight.w500, color: onDark ? Colors.white70 : CgColors.textMuted)),
            ],
          ),
        ],
      );
}

/// Square tinted icon tile used for leading icons in rows and cards.
class CgIconTile extends StatelessWidget {
  final IconData icon;
  final Color color;
  final Color background;
  final double size;
  const CgIconTile({required this.icon, required this.color, required this.background, this.size = 40, super.key});

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        decoration: BoxDecoration(color: background, borderRadius: BorderRadius.circular(size * 0.26)),
        child: Icon(icon, color: color, size: size * 0.5),
      );
}


/// Status pill. Always icon/dot + text, never colour alone.
class CgBadge extends StatelessWidget {
  final String text;
  final Color fg;
  final Color bg;
  final Color? borderColor;
  final IconData? icon;
  const CgBadge(this.text, {required this.fg, required this.bg, this.icon, this.borderColor, super.key});

  factory CgBadge.success(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.successText, bg: CgColors.successSoft, borderColor: CgColors.successBorder, icon: icon);
  factory CgBadge.warning(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.warning, bg: CgColors.warningSoft, borderColor: CgColors.warningBorder, icon: icon);
  factory CgBadge.error(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.errorText, bg: CgColors.errorSoft, borderColor: CgColors.errorBorder, icon: icon);
  factory CgBadge.info(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.infoText, bg: CgColors.infoSoft, borderColor: CgColors.infoBorder, icon: icon);
  factory CgBadge.neutral(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.text2, bg: CgColors.surface2, borderColor: CgColors.border, icon: icon);
  factory CgBadge.primary(String text, {IconData? icon}) =>
      CgBadge(text, fg: CgColors.primaryDeep, bg: CgColors.primarySoft, borderColor: CgColors.primaryBorder, icon: icon);

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 3.5),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(CgRadius.pill),
        border: Border.all(color: borderColor ?? fg.withValues(alpha: 0.18)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (icon != null) ...[
            Icon(icon, size: 13, color: fg),
            const SizedBox(width: 4),
          ],
          Flexible(
            child: Text(text,
                overflow: TextOverflow.ellipsis,
                maxLines: 1,
                style: TextStyle(color: fg, fontSize: 12, height: 1.35, fontWeight: FontWeight.w600)),
          ),
        ],
      ),
    );
  }
}


/// Photo or initials. Initials show when there is no photo, while it loads and when it fails, so a network
/// hiccup never shows a broken image.
class CgAvatar extends StatelessWidget {
  final String name;
  final String? photoUrl;
  final Map<String, String>? headers;
  final double size;
  const CgAvatar({required this.name, this.photoUrl, this.headers, this.size = 40, super.key});

  String get _initials {
    final parts = name.trim().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
    if (parts.isEmpty) return '?';
    if (parts.length == 1) return parts.first.substring(0, 1).toUpperCase();
    return (parts.first.substring(0, 1) + parts.last.substring(0, 1)).toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    final initials = Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: BoxDecoration(color: CgColors.primarySoft2, shape: BoxShape.circle, border: Border.all(color: CgColors.border)),
      child: Text(_initials, style: TextStyle(color: CgColors.primaryDeep, fontWeight: FontWeight.w800, fontSize: size * 0.36)),
    );
    final url = photoUrl;
    if (url == null || url.isEmpty) return initials;
    final cachePx = (size * MediaQuery.devicePixelRatioOf(context)).round();
    return SizedBox(
      width: size,
      height: size,
      child: ClipOval(
        child: Stack(fit: StackFit.expand, children: [
          initials,
          Image.network(
            url,
            headers: headers,
            fit: BoxFit.cover,
            cacheWidth: cachePx,
            cacheHeight: cachePx,
            loadingBuilder: (context, child, progress) => progress == null ? child : const SizedBox.shrink(),
            errorBuilder: (context, error, stack) => const SizedBox.shrink(),
          ),
        ]),
      ),
    );
  }
}
