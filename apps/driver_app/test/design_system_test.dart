import 'package:driver_app/core/theme.dart';
import 'package:driver_app/widgets/cg.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  testWidgets('CgAvatar shows initials when there is no photo', (tester) async {
    await tester.pumpWidget(const MaterialApp(home: Scaffold(body: CgAvatar(name: 'Ravi Shah'))));
    expect(find.text('RS'), findsOneWidget);
  });

  testWidgets('CgAvatar falls back to initials when the photo fails to load', (tester) async {
    await tester.pumpWidget(const MaterialApp(
        home: Scaffold(body: CgAvatar(name: 'Ravi Shah', photoUrl: 'http://127.0.0.1:1/none.jpg'))));
    await tester.pump();
    expect(find.text('RS'), findsOneWidget);
  });

  test('buildTheme keeps driver-sized buttons', () {
    final t = buildTheme();
    expect(t.filledButtonTheme.style!.minimumSize!.resolve({})!.height, 52);
    expect(t.outlinedButtonTheme.style!.minimumSize!.resolve({})!.height, 48);
  });

  testWidgets('CgBadge.warning renders text and icon', (tester) async {
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: CgBadge.warning('x', icon: Icons.timer))));
    expect(find.text('x'), findsOneWidget);
    expect(find.byIcon(Icons.timer), findsOneWidget);
  });
}
