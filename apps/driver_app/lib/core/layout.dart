import 'package:flutter/widgets.dart';

import 'theme.dart';

/// Screen size classes shared by every page, so phones, tablets and computers get the same rules.
///
/// - compact: phones in portrait (below 600 logical pixels wide)
/// - medium: large phones in landscape, small tablets (600 to 1023)
/// - expanded: tablets in landscape, laptops and desktop browsers (1024 and wider)
enum CgWidth { compact, medium, expanded }

class CgLayout {
  CgLayout._();

  static const double mediumFrom = 600;
  static const double expandedFrom = 1024;

  /// A phone held sideways: little height, so headers and gaps shrink.
  static const double shortHeightBelow = 500;

  static CgWidth widthOf(double width) => width >= expandedFrom
      ? CgWidth.expanded
      : width >= mediumFrom
      ? CgWidth.medium
      : CgWidth.compact;

  static CgWidth of(BuildContext context) => widthOf(MediaQuery.sizeOf(context).width);

  static bool isShort(BuildContext context) => MediaQuery.sizeOf(context).height < shortHeightBelow;

  /// Two columns on computers and wide tablets, and on a phone held sideways, where one long column would show
  /// only a few lines at a time.
  static bool useTwoColumns(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    return size.width >= expandedFrom || (size.width >= 700 && size.height < shortHeightBelow);
  }

  /// Side padding: tight on phones, roomier on bigger screens.
  static double gutter(BuildContext context) => switch (of(context)) {
    CgWidth.compact => CgSpace.md,
    CgWidth.medium => CgSpace.lg,
    CgWidth.expanded => CgSpace.xl,
  };

  /// Space between stacked blocks; smaller when the screen is short.
  static double gap(BuildContext context) => isShort(context) ? CgSpace.sm : CgSpace.lg;
}

/// Scrollable page body, centred and capped in width. [narrowMaxWidth] applies to one-column layouts and
/// [wideMaxWidth] when [CgLayout.useTwoColumns] is true.
class CgPageBody extends StatelessWidget {
  final List<Widget> children;
  final double narrowMaxWidth;
  final double wideMaxWidth;
  final EdgeInsetsGeometry? padding;
  const CgPageBody({required this.children, this.narrowMaxWidth = 640, this.wideMaxWidth = 1120, this.padding, super.key});

  @override
  Widget build(BuildContext context) {
    final g = CgLayout.gutter(context);
    final short = CgLayout.isShort(context);
    return Center(
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: CgLayout.useTwoColumns(context) ? wideMaxWidth : narrowMaxWidth),
        child: ListView(padding: padding ?? EdgeInsets.fromLTRB(g, short ? CgSpace.sm : CgSpace.md, g, CgSpace.xl), children: children),
      ),
    );
  }
}

/// Two columns side by side when [CgLayout.useTwoColumns] is true, otherwise [start] followed by [end] in one column.
class CgSplit extends StatelessWidget {
  final List<Widget> start;
  final List<Widget> end;
  final int startFlex;
  final int endFlex;
  const CgSplit({required this.start, required this.end, this.startFlex = 1, this.endFlex = 1, super.key});

  @override
  Widget build(BuildContext context) {
    if (!CgLayout.useTwoColumns(context)) {
      return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [...start, ...end]);
    }
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          flex: startFlex,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: start),
        ),
        SizedBox(width: CgLayout.gutter(context)),
        Expanded(
          flex: endFlex,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: end),
        ),
      ],
    );
  }
}
