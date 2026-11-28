import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/theme.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../widgets/ui.dart';
import '../verify/verify_screen.dart';
import 'gps_card.dart';
import '../emergency/emergency_screen.dart';

/// Dashboard: the driver's bus and route, the trip controls, live counts and the student list.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final home = app.home;
    final bus = app.bus;
    final trip = app.trip;

    return Scaffold(
      appBar: AppBar(
        title: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(app.driverName ?? home?.fullName ?? 'Driver', style: const TextStyle(fontWeight: FontWeight.w700)),
          if (app.employeeCode != null) Text('ID ${app.employeeCode}', style: const TextStyle(fontSize: 12, color: CgColors.textMuted)),
        ]),
        actions: [
          IconButton(tooltip: 'Refresh', onPressed: app.loadHome, icon: const Icon(Icons.refresh)),
          PopupMenuButton<String>(
            onSelected: (v) => v == 'out' ? app.signOut() : null,
            itemBuilder: (_) => const [PopupMenuItem(value: 'out', child: Text('Sign out'))],
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: app.loadHome,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (app.homeError != null) StatusBanner.error(app.homeError!),
            if (home == null && app.homeError == null) const Padding(padding: EdgeInsets.all(48), child: Center(child: CircularProgressIndicator())),
            if (home != null && bus == null)
              const StatusBanner.warning('You are not assigned to a bus. Ask the school office to assign you as a bus driver.'),
            if (bus != null) ...[
              _BusCard(bus: bus),
              const SizedBox(height: 12),
              FilledButton.icon(
                key: const Key('open-emergency'),
                style: FilledButton.styleFrom(backgroundColor: CgColors.danger),
                onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const EmergencyScreen())),
                icon: const Icon(Icons.sos),
                label: const Text('Emergency / SOS'),
              ),
              const SizedBox(height: 12),
              _TripCard(trip: trip, bus: bus),
              const SizedBox(height: 12),
              if (app.tracker != null) ...[const GpsCard(), const SizedBox(height: 12)],
              _Counts(bus: bus, trip: trip),
              const SizedBox(height: 12),
              const SectionTitle('Students'),
              for (final s in bus.roster) _StudentTile(s, trip: trip),
              if (bus.roster.isEmpty) const Text('No students are assigned to this bus.', style: TextStyle(color: CgColors.textMuted)),
            ],
            const SizedBox(height: 24),
          ],
        ),
      ),
      floatingActionButton: trip?.state == TripState.active && bus != null
          ? FloatingActionButton.extended(
              onPressed: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => VerifyScreen(trip: trip!, bus: bus))),
              icon: const Icon(Icons.contactless_outlined),
              label: const Text('Verify student'),
            )
          : null,
    );
  }
}

class _BusCard extends StatelessWidget {
  final DriverBus bus;
  const _BusCard({required this.bus});

  @override
  Widget build(BuildContext context) => Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(children: [
            const CircleAvatar(radius: 24, backgroundColor: CgColors.infoSoft, child: Icon(Icons.directions_bus, color: CgColors.primary)),
            const SizedBox(width: 14),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text('Bus ${bus.busNumber}', style: Theme.of(context).textTheme.titleMedium),
                if (bus.registrationNumber != null) Text(bus.registrationNumber!, style: const TextStyle(color: CgColors.textMuted)),
                Text('Route: ${bus.routeName ?? 'none'} · ${bus.stops.length} stops', style: const TextStyle(color: CgColors.textMuted)),
              ]),
            ),
          ]),
        ),
      );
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
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('End this trip?'),
        content: const Text('Students still recorded on the bus will be reported to the school office. Nobody is marked as having left the bus.'),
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
          icon: const Icon(Icons.warning_amber_rounded, color: CgColors.danger),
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
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            Text('Trip', style: Theme.of(context).textTheme.titleMedium),
            const Spacer(),
            StatusChip.trip(t?.state),
          ]),
          const SizedBox(height: 8),
          if (t == null) ...[
            const Text('No trip running. Choose the direction to start.', style: TextStyle(color: CgColors.textMuted)),
            const SizedBox(height: 12),
            FilledButton.icon(
              onPressed: app.working ? null : () => _run(context, () => app.startTrip(TripDirection.toSchool)),
              icon: const Icon(Icons.school_outlined),
              label: const Text('Start morning trip (to school)'),
            ),
            const SizedBox(height: 8),
            OutlinedButton.icon(
              onPressed: app.working ? null : () => _run(context, () => app.startTrip(TripDirection.fromSchool)),
              icon: const Icon(Icons.home_outlined),
              label: const Text('Start afternoon trip (to homes)'),
            ),
          ] else ...[
            Text(t.direction == TripDirection.toSchool ? 'Morning · home stops to school' : 'Afternoon · school to home stops'),
            if (t.startedAt != null) Text('Started ${formatTime(t.startedAt!)}', style: const TextStyle(color: CgColors.textMuted)),
            const SizedBox(height: 12),
            Row(children: [
              Expanded(
                child: t.state == TripState.paused
                    ? FilledButton.icon(onPressed: app.working ? null : () => _run(context, app.resumeTrip), icon: const Icon(Icons.play_arrow), label: const Text('Resume'))
                    : OutlinedButton.icon(onPressed: app.working ? null : () => _run(context, app.pauseTrip), icon: const Icon(Icons.pause), label: const Text('Pause')),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: OutlinedButton.icon(
                  style: OutlinedButton.styleFrom(foregroundColor: CgColors.danger),
                  onPressed: app.working ? null : () => _end(context, app),
                  icon: const Icon(Icons.stop_circle_outlined),
                  label: const Text('End trip'),
                ),
              ),
            ]),
            if (t.state == TripState.paused)
              const Padding(padding: EdgeInsets.only(top: 8), child: Text('Paused: student scans are refused until you resume.', style: TextStyle(color: CgColors.warning))),
          ],
        ]),
      ),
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
    return Row(children: [
      Expanded(child: CountTile('Assigned', bus.roster.length, Icons.groups_outlined, CgColors.primary)),
      const SizedBox(width: 8),
      Expanded(child: CountTile('On bus', onBus, Icons.event_seat_outlined, CgColors.success)),
      const SizedBox(width: 8),
      Expanded(child: CountTile('Not boarded', notBoarded < 0 ? 0 : notBoarded, Icons.hourglass_empty, CgColors.warning)),
      const SizedBox(width: 8),
      Expanded(child: CountTile(morning ? 'At school' : 'Home', exited, Icons.check_circle_outline, CgColors.textMuted)),
    ]);
  }
}

class _StudentTile extends StatelessWidget {
  final RosterStudent s;
  final Trip? trip;
  const _StudentTile(this.s, {required this.trip});

  @override
  Widget build(BuildContext context) {
    final morning = trip?.direction != TripDirection.fromSchool;
    final issue = morning ? s.pickupStopIssue : s.dropStopIssue;
    final stop = morning ? s.pickupStopName : s.dropStopName;
    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: ListTile(
        leading: CircleAvatar(
          backgroundColor: s.onBus ? CgColors.successSoft : CgColors.background,
          child: Icon(s.onBus ? Icons.event_seat : Icons.person_outline, color: s.onBus ? CgColors.success : CgColors.textMuted),
        ),
        title: Text(s.fullName),
        subtitle: Text(issue ?? '${s.grade == null ? '' : 'Class ${s.grade} · '}${stop ?? ''}',
            style: TextStyle(color: issue != null ? CgColors.danger : CgColors.textMuted)),
        trailing: Text(s.onBus ? 'On bus' : checkpointLabelOrDash(s.lastEventToday), style: const TextStyle(fontSize: 12)),
      ),
    );
  }
}

String checkpointLabelOrDash(String? e) => e == null ? '—' : checkpointLabel(e);
