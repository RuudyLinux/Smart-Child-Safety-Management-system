import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../core/layout.dart';
import '../../offline/saved_scans_card.dart';
import '../../offline/scan_queue.dart';
import '../../router.dart';
import '../../core/theme.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../../widgets/ui.dart';
import '../emergency/emergency_screen.dart';
import '../profile/profile_screen.dart';
import '../shell/driver_shell.dart';
import '../students/students_screen.dart';
import '../verify/verify_screen.dart';
import 'gps_card.dart';

/// Dashboard: greeting, the trip and its controls, Verify student and Emergency, live counts, GPS and the students.
/// Phones: one column. Computers, wide tablets and phones held sideways: trip, actions, counts and GPS on the left,
/// the students on the right.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key});

  static const double maxWidth = 760;
  static const double wideMaxWidth = 1240;

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final home = app.home;
    final bus = app.bus;
    final trip = app.trip;
    final name = app.driverName ?? home?.fullName ?? 'Driver';
    // Inside the menu the top bar holds the brand, refresh and profile; on its own this screen shows them itself.
    final shell = GoRouter.maybeOf(context) != null;

    final short = CgLayout.isShort(context);
    final gutter = CgLayout.gutter(context);
    return Scaffold(
      body: SafeArea(
        bottom: false,
        child: RefreshIndicator(
          onRefresh: app.loadHome,
          child: CgPageBody(
            narrowMaxWidth: maxWidth,
            wideMaxWidth: wideMaxWidth,
            padding: EdgeInsets.fromLTRB(gutter, CgSpace.sm, gutter, CgSpace.xxl),
            children: [
              if (!shell) ...[
                _Header(name: name, employeeCode: app.employeeCode ?? home?.employeeCode),
                SizedBox(height: CgLayout.gap(context)),
              ],
              Text(_greeting(name), style: short ? CgText.h2 : CgText.h1),
              const SizedBox(height: 2),
              Text(
                [DateFormat('EEEE, d MMMM').format(DateTime.now()), if (bus != null) bus.busNumber].join(' · '),
                style: CgText.small,
              ),
              SizedBox(height: CgLayout.gap(context)),
              if (app.homeError != null) StatusBanner.error(app.homeError!),
              if (home == null && app.homeError == null)
                const Padding(padding: EdgeInsets.all(CgSpace.xxxl), child: Center(child: CircularProgressIndicator())),
              if (home != null && bus == null)
                const StatusBanner.warning('You are not assigned to a bus. Ask the school office to assign you as a bus driver.'),
              if (bus != null)
                CgSplit(
                  startFlex: 5,
                  endFlex: 4,
                  start: [
                    CgFadeIn(child: _TripCard(trip: trip, bus: bus)),
                    if (trip?.state == TripState.active) ...[
                      FilledButton.icon(
                        key: const Key('open-verify'),
                        style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
                        onPressed: () => shell
                            ? goToTab(context, DriverTab.verify)
                            : Navigator.of(context).push(MaterialPageRoute(builder: (_) => VerifyScreen(trip: trip!, bus: bus))),
                        icon: const Icon(Icons.contactless_outlined),
                        label: const Text('Verify student'),
                      ),
                      const SizedBox(height: CgSpace.sm),
                    ],
                    FilledButton.icon(
                      key: const Key('open-emergency'),
                      style: FilledButton.styleFrom(backgroundColor: CgColors.errorText, minimumSize: const Size.fromHeight(56)),
                      onPressed: () => openPage(context, Paths.emergency, () => const EmergencyScreen()),
                      icon: const Icon(Icons.sos),
                      label: const Text('Emergency / SOS'),
                    ),
                    SizedBox(height: CgLayout.gap(context)),
                    CgFadeIn(index: 1, child: _Counts(bus: bus, trip: trip)),
                    const SizedBox(height: CgSpace.md),
                    if (app.tracker != null) const GpsCard(),
                    if (context.watch<ScanQueue?>() != null) const SavedScansCard(),
                  ],
                  end: [_Students(bus: bus, trip: trip)],
                ),
            ],
          ),
        ),
      ),
    );
  }

  static String _greeting(String name) {
    final hour = DateTime.now().hour;
    final greeting = hour < 12 ? 'Good morning' : (hour < 17 ? 'Good afternoon' : 'Good evening');
    final first = name.trim().split(RegExp(r'\s+')).first;
    return first.isEmpty ? greeting : '$greeting, $first';
  }
}

/// Brand, refresh and the driver's avatar (opens the profile, where sign-out lives).
class _Header extends StatelessWidget {
  final String name;
  final String? employeeCode;
  const _Header({required this.name, required this.employeeCode});

  @override
  Widget build(BuildContext context) {
    final app = context.read<AppState>();
    void openProfile() => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const ProfileScreen()));
    return Row(children: [
      const CgBrandLockup(markSize: 32, caption: 'Driver'),
      const Spacer(),
      IconButton(tooltip: 'Refresh', onPressed: app.loadHome, icon: const Icon(Icons.refresh_rounded)),
      const SizedBox(width: 4),
      // One accessible button: screen readers (and the web's semantics layer) get the label and the tap.
      Semantics(
        container: true,
        button: true,
        label: 'My profile',
        onTap: openProfile,
        excludeSemantics: true,
        child: Tooltip(
          message: 'My profile',
          child: InkWell(
            key: const Key('open-profile'),
            customBorder: const CircleBorder(),
            onTap: openProfile,
            child: CgAvatar(name: name, size: 36),
          ),
        ),
      ),
    ]);
  }
}

class _TripCard extends StatelessWidget {
  final Trip? trip;
  final DriverBus bus;
  const _TripCard({required this.trip, required this.bus});

  Future<void> _run(BuildContext context, Future<String?> Function() action) async {
    final error = await action();
    if (error != null && context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(error)));
    }
  }

  Future<void> _end(BuildContext context, AppState app) async {
    // Scans saved without a connection are sent first: once the trip has ended the server refuses them, and those
    // students would be reported as still on the bus.
    final queue = context.read<ScanQueue?>();
    final tripId = trip?.tripId;
    if (queue != null && tripId != null && queue.pendingForTrip(tripId) > 0) await queue.syncNow();
    if (!context.mounted) return;
    final waiting = queue == null || tripId == null ? 0 : queue.pendingForTrip(tripId);
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('End this trip?'),
        content: Text([
          if (waiting > 0)
            '$waiting saved scan(s) could not be sent yet (no connection). If you end the trip now, the server refuses them '
                'and those students are reported as still on the bus. Connect and wait for them to send, if you can.\n',
          'Students still recorded on the bus will be reported to the school office. Nobody is marked as having left the bus.',
        ].join('\n')),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancel')),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('End trip')),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;
    final (ended, error) = await app.endTrip();
    if (!context.mounted) return;
    if (error != null) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(error)));
    } else if (ended != null && ended.discrepancies.isNotEmpty) {
      await showDialog<void>(
        context: context,
        builder: (c) => AlertDialog(
          icon: const Icon(Icons.warning_amber_rounded, color: CgColors.errorText),
          title: const Text('Students still recorded on board'),
          content: Text('${ended.discrepancies.map((d) => d.studentName).join(', ')}\n\nThe school office has been alerted. Check the bus now.'),
          actions: [FilledButton(onPressed: () => Navigator.pop(c), child: const Text('OK'))],
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final t = trip;
    final morning = t?.direction != TripDirection.fromSchool;
    return CgCard(
      title: 'Trip',
      subtitle: '${bus.routeName ?? 'No route'} · ${bus.stops.length} stops',
      trailing: StatusChip.trip(t?.state),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        if (t == null) ...[
          const Text('No trip running. Choose the direction to start.', style: CgText.body),
          const SizedBox(height: CgSpace.md),
          FilledButton.icon(
            onPressed: app.working ? null : () => _run(context, () => app.startTrip(TripDirection.toSchool)),
            icon: const Icon(Icons.school_outlined),
            label: const Text('Start morning trip (to school)'),
          ),
          const SizedBox(height: CgSpace.xs),
          OutlinedButton.icon(
            onPressed: app.working ? null : () => _run(context, () => app.startTrip(TripDirection.fromSchool)),
            icon: const Icon(Icons.home_outlined),
            label: const Text('Start afternoon trip (to homes)'),
          ),
        ] else ...[
          Align(
            alignment: Alignment.centerLeft,
            child: CgStatusPill(
              tone: t.state == TripState.paused ? CgTone.warning : CgTone.success,
              label: morning ? 'Morning · home stops to school' : 'Afternoon · school to home stops',
              headline: [
                t.state == TripState.paused ? 'Trip paused' : 'Trip in progress',
                if (t.startedAt != null) 'since ${formatTime(t.startedAt!)}',
              ].join(' · '),
            ),
          ),
          const SizedBox(height: CgSpace.md),
          Row(children: [
            Expanded(
              child: t.state == TripState.paused
                  ? FilledButton.icon(
                      onPressed: app.working ? null : () => _run(context, app.resumeTrip), icon: const Icon(Icons.play_arrow), label: const Text('Resume'))
                  : OutlinedButton.icon(
                      onPressed: app.working ? null : () => _run(context, app.pauseTrip), icon: const Icon(Icons.pause), label: const Text('Pause')),
            ),
            const SizedBox(width: CgSpace.xs),
            Expanded(
              child: OutlinedButton.icon(
                style: OutlinedButton.styleFrom(foregroundColor: CgColors.errorText, side: const BorderSide(color: CgColors.errorBorder)),
                onPressed: app.working ? null : () => _end(context, app),
                icon: const Icon(Icons.stop_circle_outlined),
                label: const Text('End trip'),
              ),
            ),
          ]),
          if (t.state == TripState.paused)
            const Padding(
              padding: EdgeInsets.only(top: CgSpace.sm),
              child: Text('Paused: student scans are refused until you resume.', style: TextStyle(color: CgColors.warning, fontWeight: FontWeight.w500)),
            ),
        ],
      ]),
    );
  }
}

class _Counts extends StatelessWidget {
  final DriverBus bus;
  final Trip? trip;
  const _Counts({required this.bus, required this.trip});

  @override
  Widget build(BuildContext context) {
    final morning = trip?.direction != TripDirection.fromSchool;
    final exitEvent = morning ? 'SchoolArrival' : 'BusDropoff';
    final onBus = bus.roster.where((s) => s.onBus).length;
    final exited = trip == null ? 0 : bus.roster.where((s) => s.lastEventToday == exitEvent).length;
    final notBoarded = trip == null ? bus.roster.length : bus.roster.length - onBus - exited;
    return CgKpiGrid(children: [
      CgKpi(label: 'Assigned', value: '${bus.roster.length}', icon: Icons.groups_outlined, tone: CgTone.primary, note: 'Students on this bus'),
      CgKpi(label: 'On bus', value: '$onBus', icon: Icons.event_seat_outlined, tone: CgTone.success, note: 'Recorded on board'),
      CgKpi(
          label: 'Not boarded',
          value: '${notBoarded < 0 ? 0 : notBoarded}',
          icon: Icons.hourglass_empty_rounded,
          tone: CgTone.warning,
          note: 'Still to scan'),
      CgKpi(
          label: morning ? 'At school' : 'Home',
          value: '$exited',
          icon: Icons.check_circle_outline_rounded,
          tone: CgTone.neutral,
          note: morning ? 'Arrival recorded' : 'Drop-off recorded'),
    ]);
  }
}

class _Students extends StatelessWidget {
  final DriverBus bus;
  final Trip? trip;
  const _Students({required this.bus, required this.trip});

  @override
  Widget build(BuildContext context) {
    final morning = trip?.direction != TripDirection.fromSchool;
    final roster = bus.roster;
    return CgCard(
      title: 'Students (${roster.length})',
      subtitle: morning ? 'Pickup stops' : 'Drop-off stops',
      padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.md, 0),
      child: roster.isEmpty
          ? const Padding(
              padding: EdgeInsets.symmetric(vertical: CgSpace.md),
              child: Text('No students are assigned to this bus.', style: CgText.small),
            )
          : Column(children: [
              for (final (i, s) in roster.indexed)
                CgRow(
                  divider: i != roster.length - 1,
                  leading: CgAvatar(name: s.fullName, size: 36),
                  title: s.fullName,
                  subtitle: rosterSubtitle(s, morning),
                  trailing: rosterBadge(s, morning),
                ),
            ]),
    );
  }
}
