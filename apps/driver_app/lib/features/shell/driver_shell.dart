import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../core/layout.dart';
import '../../core/theme.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../../router.dart';

/// The signed-in app's sections, in menu order.
enum DriverTab { home, students, verify, profile }

/// Moves the driver to another section by its address, for example the dashboard's "Verify student" button.
void goToTab(BuildContext context, DriverTab tab) => GoRouter.of(context).go(Paths.tabs[tab.index]);

/// Signed-in frame: Home | Students | Verify | Profile.
///
/// Phones get a bottom bar, tablets a rail and computers a labelled sidebar. Each section has its own address
/// (see [Paths]), so the browser's Back button and the phone's back gesture return to the previous section. The
/// sections keep their state when the window is resized. The SOS button sits in the top bar of every section except
/// Home, which has its own large SOS button.
class DriverShell extends StatefulWidget {
  final StatefulNavigationShell navigationShell;
  const DriverShell({required this.navigationShell, super.key});

  @override
  State<DriverShell> createState() => _DriverShellState();
}

class _DriverShellState extends State<DriverShell> {
  /// Keeps the section stack when a resize moves it into a different layout.
  final _bodyKey = GlobalKey(debugLabel: 'driver-sections');

  static const _items = [
    (DriverTab.home, Icons.space_dashboard_outlined, Icons.space_dashboard_rounded, 'Home'),
    (DriverTab.students, Icons.groups_outlined, Icons.groups_rounded, 'Students'),
    (DriverTab.verify, Icons.contactless_outlined, Icons.contactless_rounded, 'Verify'),
    (DriverTab.profile, Icons.person_outline_rounded, Icons.person_rounded, 'Profile'),
  ];

  DriverTab get _tab => _items[widget.navigationShell.currentIndex].$1;

  void _select(int i) => widget.navigationShell.goBranch(i, initialLocation: i == widget.navigationShell.currentIndex);

  PreferredSizeWidget _topBar(BuildContext context, {required bool brand}) {
    final app = context.read<AppState>();
    final tab = _tab;
    return AppBar(
      automaticallyImplyLeading: false,
      titleSpacing: CgLayout.gutter(context),
      title: brand
          ? Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                const CgBrandMark(size: 30),
                const SizedBox(width: 10),
                Flexible(child: Text(_items[tab.index].$4, maxLines: 1, overflow: TextOverflow.ellipsis)),
              ],
            )
          : Text(_items[tab.index].$4, maxLines: 1, overflow: TextOverflow.ellipsis),
      actions: [
        if (tab == DriverTab.home || tab == DriverTab.students)
          IconButton(tooltip: 'Refresh', onPressed: app.loadHome, icon: const Icon(Icons.refresh_rounded)),
        if (tab != DriverTab.home)
          Padding(
            padding: const EdgeInsets.only(left: 4),
            child: FilledButton.icon(
              key: const Key('bar-emergency'),
              style: FilledButton.styleFrom(
                backgroundColor: CgColors.errorText,
                minimumSize: const Size(0, 40),
                padding: const EdgeInsets.symmetric(horizontal: 14),
              ),
              onPressed: () => context.push(Paths.emergency),
              icon: const Icon(Icons.sos, size: 20),
              label: const Text('SOS'),
            ),
          ),
        SizedBox(width: CgLayout.gutter(context) - 4),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final index = widget.navigationShell.currentIndex;
    final body = KeyedSubtree(key: _bodyKey, child: widget.navigationShell);

    // The phone's back gesture on another section returns to Home before it leaves the app.
    return PopScope(
      canPop: index == 0,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) _select(0);
      },
      child: Builder(
        builder: (context) {
          switch (CgLayout.of(context)) {
            case CgWidth.compact:
              return Scaffold(
                appBar: _topBar(context, brand: true),
                body: body,
                bottomNavigationBar: DecoratedBox(
                  decoration: const BoxDecoration(
                    border: Border(top: BorderSide(color: CgColors.border)),
                  ),
                  child: NavigationBar(
                    key: const Key('nav-bar'),
                    selectedIndex: index,
                    onDestinationSelected: _select,
                    labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
                    height: CgLayout.isShort(context) ? 56 : null,
                    destinations: [
                      for (final i in _items) NavigationDestination(icon: Icon(i.$2), selectedIcon: Icon(i.$3), label: i.$4, tooltip: ''),
                    ],
                  ),
                ),
              );
            case CgWidth.medium:
            case CgWidth.expanded:
              final wide = CgLayout.of(context) == CgWidth.expanded;
              return Scaffold(
                body: Row(
                  children: [
                    DecoratedBox(
                      decoration: const BoxDecoration(
                        border: Border(right: BorderSide(color: CgColors.border)),
                      ),
                      child: SafeArea(
                        right: false,
                        child: Column(
                          children: [
                            Expanded(
                              child: NavigationRail(
                                key: Key(wide ? 'nav-sidebar' : 'nav-rail'),
                                extended: wide,
                                minExtendedWidth: 232,
                                selectedIndex: index,
                                onDestinationSelected: _select,
                                labelType: wide ? NavigationRailLabelType.none : NavigationRailLabelType.all,
                                groupAlignment: -0.9,
                                leading: Padding(
                                  padding: const EdgeInsets.only(top: CgSpace.xs, bottom: CgSpace.md),
                                  child: wide ? const CgBrandLockup(markSize: 32, caption: 'Driver') : const CgBrandMark(size: 34),
                                ),
                                destinations: [
                                  for (final i in _items) NavigationRailDestination(icon: Icon(i.$2), selectedIcon: Icon(i.$3), label: Text(i.$4)),
                                ],
                              ),
                            ),
                            if (wide) const _DriverFooter(),
                          ],
                        ),
                      ),
                    ),
                    Expanded(
                      child: Scaffold(appBar: _topBar(context, brand: false), body: body),
                    ),
                  ],
                ),
              );
          }
        },
      ),
    );
  }
}

/// Signed-in driver at the foot of the sidebar; opens Profile.
class _DriverFooter extends StatelessWidget {
  const _DriverFooter();

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final name = app.driverName ?? app.home?.fullName ?? 'Driver';
    final code = app.employeeCode ?? app.home?.employeeCode;
    return Container(
      width: 232,
      decoration: const BoxDecoration(
        color: CgColors.card,
        border: Border(top: BorderSide(color: CgColors.border)),
      ),
      child: Padding(
        padding: const EdgeInsets.all(CgSpace.xs),
        child: Material(
          color: Colors.transparent,
          child: InkWell(
            borderRadius: BorderRadius.circular(CgRadius.md),
            onTap: () => goToTab(context, DriverTab.profile),
            child: Padding(
              padding: const EdgeInsets.all(CgSpace.xs),
              child: Row(
                children: [
                  CgAvatar(name: name, size: 36),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(name, maxLines: 1, overflow: TextOverflow.ellipsis, style: CgText.bodyStrong),
                        if (code != null) Text('ID $code', maxLines: 1, overflow: TextOverflow.ellipsis, style: CgText.caption),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
