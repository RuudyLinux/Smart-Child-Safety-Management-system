import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/layout.dart';
import '../../core/theme.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../emergency/emergency_screen.dart';
import '../home/home_screen.dart';
import '../profile/profile_screen.dart';
import '../students/students_screen.dart';
import '../verify/verify_tab.dart';

/// The signed-in app's sections, in menu order.
enum DriverTab { home, students, verify, profile }

/// Which section is showing. Screens inside the shell use it to move the driver to another section, for example
/// the dashboard's "Verify student" button.
class ShellController extends ChangeNotifier {
  DriverTab _tab = DriverTab.home;
  DriverTab get tab => _tab;

  void go(DriverTab tab) {
    if (tab == _tab) return;
    _tab = tab;
    notifyListeners();
  }
}

/// Signed-in frame: Home | Students | Verify | Profile.
///
/// Phones get a bottom bar, tablets a rail and computers a labelled sidebar. The sections are the same widgets in
/// every layout, so a window resize keeps each section's state. The SOS button sits in the top bar of every section
/// except Home, which has its own large SOS button.
class DriverShell extends StatefulWidget {
  const DriverShell({super.key});

  @override
  State<DriverShell> createState() => _DriverShellState();
}

class _DriverShellState extends State<DriverShell> {
  final _shell = ShellController();

  /// Keeps the section stack when a resize moves it into a different layout.
  final _bodyKey = GlobalKey(debugLabel: 'driver-sections');

  static const _items = [
    (DriverTab.home, Icons.space_dashboard_outlined, Icons.space_dashboard_rounded, 'Home'),
    (DriverTab.students, Icons.groups_outlined, Icons.groups_rounded, 'Students'),
    (DriverTab.verify, Icons.contactless_outlined, Icons.contactless_rounded, 'Verify'),
    (DriverTab.profile, Icons.person_outline_rounded, Icons.person_rounded, 'Profile'),
  ];

  @override
  void initState() {
    super.initState();
    _shell.addListener(_changed);
  }

  void _changed() => setState(() {});

  @override
  void dispose() {
    _shell.removeListener(_changed);
    _shell.dispose();
    super.dispose();
  }

  void _select(int i) => _shell.go(_items[i].$1);

  PreferredSizeWidget _topBar(BuildContext context, {required bool brand}) {
    final app = context.read<AppState>();
    final tab = _shell.tab;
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
              onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const EmergencyScreen())),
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
    final index = _shell.tab.index;
    final body = IndexedStack(
      key: _bodyKey,
      index: index,
      children: const [HomeScreen(), StudentsScreen(), VerifyTab(), ProfileScreen(embedded: true)],
    );

    return ChangeNotifierProvider.value(
      value: _shell,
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
            onTap: () => context.read<ShellController>().go(DriverTab.profile),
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
