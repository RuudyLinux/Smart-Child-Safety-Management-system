import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import 'core/theme.dart';
import 'features/auth/sign_in_screen.dart';
import 'features/emergency/emergency_screen.dart';
import 'features/home/home_screen.dart';
import 'features/profile/change_password_screen.dart';
import 'features/profile/profile_screen.dart';
import 'features/shell/driver_shell.dart';
import 'features/students/students_screen.dart';
import 'features/verify/verify_tab.dart';
import 'state/app_state.dart';
import 'widgets/cg.dart';

/// Page addresses. On the web they appear after `#` (for example `.../driver/#/students`), so the browser's Back and
/// Forward buttons move between sections and pages, and a reload stays where the driver was. GitHub Pages cannot
/// serve deep paths, which is why the hash form is kept.
class Paths {
  Paths._();
  static const loading = '/loading';
  static const signIn = '/sign-in';
  static const home = '/home';
  static const students = '/students';
  static const verify = '/verify';
  static const profile = '/profile';
  static const emergency = '/emergency';
  static const changePassword = '/change-password';

  static const tabs = [home, students, verify, profile];
}

/// Pages that need a signed-in driver are sent to sign-in; the page asked for is kept in `from` and opened after.
GoRouter buildRouter(AppState app, {String initialLocation = Paths.home}) {
  // Pages opened on top (Emergency, Change password) also get their address, so the browser's Back closes them.
  GoRouter.optionURLReflectsImperativeAPIs = true;
  return _router(app, initialLocation);
}

GoRouter _router(AppState app, String initialLocation) => GoRouter(
      initialLocation: initialLocation,
      refreshListenable: app,
      redirect: (context, state) {
        final loc = state.matchedLocation;
        final from = state.uri.queryParameters['from'];
        String withFrom(String to) => Uri(path: to, queryParameters: {'from': state.uri.toString()}).toString();
        switch (app.status) {
          case AuthStatus.loading:
            return loc == Paths.loading ? null : withFrom(Paths.loading);
          case AuthStatus.needsActivation:
          case AuthStatus.needsSignIn:
            if (loc == Paths.signIn) return null;
            return loc == Paths.loading && from != null
                ? Uri(path: Paths.signIn, queryParameters: {'from': from}).toString()
                : withFrom(Paths.signIn);
          case AuthStatus.signedIn:
            if (loc == Paths.loading || loc == Paths.signIn) return _safe(from) ?? Paths.home;
            return null;
        }
      },
      routes: [
        GoRoute(path: '/', redirect: (_, _) => Paths.home),
        GoRoute(path: Paths.loading, builder: (_, _) => const _Loading()),
        GoRoute(path: Paths.signIn, builder: (_, _) => const SignInScreen()),
        StatefulShellRoute.indexedStack(
          builder: (context, state, shell) => DriverShell(navigationShell: shell),
          branches: [
            StatefulShellBranch(routes: [GoRoute(path: Paths.home, builder: (_, _) => const HomeScreen())]),
            StatefulShellBranch(routes: [GoRoute(path: Paths.students, builder: (_, _) => const StudentsScreen())]),
            StatefulShellBranch(routes: [GoRoute(path: Paths.verify, builder: (_, _) => const VerifyTab())]),
            StatefulShellBranch(routes: [GoRoute(path: Paths.profile, builder: (_, _) => const ProfileScreen(embedded: true))]),
          ],
        ),
        GoRoute(path: Paths.emergency, builder: (_, _) => const EmergencyScreen()),
        GoRoute(path: Paths.changePassword, builder: (_, _) => const ChangePasswordScreen()),
      ],
      errorBuilder: (context, state) => const _NotFound(),
    );

/// Only our own pages may be reopened after sign-in.
String? _safe(String? from) {
  if (from == null) return null;
  final path = Uri.tryParse(from)?.path;
  if (path == null || path == Paths.loading || path == Paths.signIn) return null;
  return path.startsWith('/') && !path.startsWith('//') ? from : null;
}

/// Pushes a page by address inside the app, or as a plain page where there is no router (widget tests of one screen).
Future<T?> openPage<T>(BuildContext context, String location, Widget Function() page) =>
    GoRouter.maybeOf(context) != null
        ? context.push<T>(location)
        : Navigator.of(context).push<T>(MaterialPageRoute(builder: (_) => page()));

class _Loading extends StatelessWidget {
  const _Loading();

  @override
  Widget build(BuildContext context) => const Scaffold(
        body: Center(
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            CgBrandMark(size: 52),
            SizedBox(height: CgSpace.lg),
            SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5)),
          ]),
        ),
      );
}

class _NotFound extends StatelessWidget {
  const _NotFound();

  @override
  Widget build(BuildContext context) => Scaffold(
        body: Center(
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            const Text('This page does not exist.', style: CgText.h2),
            const SizedBox(height: CgSpace.md),
            FilledButton(onPressed: () => context.go(Paths.home), child: const Text('Go to Home')),
          ]),
        ),
      );
}
