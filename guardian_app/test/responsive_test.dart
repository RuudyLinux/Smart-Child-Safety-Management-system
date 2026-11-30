import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:guardian_app/core/theme.dart';
import 'package:guardian_app/widgets/cg_glass.dart';
import 'package:guardian_app/widgets/cg_navigation.dart';

void main() {
  const items = [
    CgNavItem(Icons.home_outlined, Icons.home_rounded, 'Home'),
    CgNavItem(Icons.family_restroom_outlined, Icons.family_restroom_rounded, 'Children'),
    CgNavItem(Icons.how_to_reg_outlined, Icons.how_to_reg_rounded, 'Pickups'),
    CgNavItem(Icons.insights_outlined, Icons.insights_rounded, 'Reports'),
    CgNavItem(Icons.person_outline_rounded, Icons.person_rounded, 'Profile'),
  ];

  Future<void> rail(WidgetTester t, Size size) async {
    t.view.physicalSize = size;
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.reset);
    await t.pumpWidget(MaterialApp(
      theme: buildCgTheme(),
      home: Scaffold(
        body: Row(children: [
          CgNavRail(
            index: 0,
            items: items,
            onSelect: (_) {},
            trailing: IconButton(onPressed: () {}, icon: const Icon(Icons.notifications_outlined)),
          ),
          const Expanded(child: SizedBox()),
        ]),
      ),
    ));
    await t.pump();
  }

  testWidgets('tablet: the rail shows the brand and every label', (t) async {
    await rail(t, const Size(820, 1180));
    expect(t.takeException(), isNull);
    expect(find.byType(CgBrandMark), findsOneWidget);
    expect(find.text('Profile'), findsOneWidget);
  });

  testWidgets('phone held sideways: the rail fits five sections in 360 px', (t) async {
    await rail(t, const Size(800, 360));
    expect(t.takeException(), isNull);
    expect(find.byType(CgBrandMark), findsNothing);
    expect(find.byIcon(Icons.person_outline_rounded), findsOneWidget);
  });
}
