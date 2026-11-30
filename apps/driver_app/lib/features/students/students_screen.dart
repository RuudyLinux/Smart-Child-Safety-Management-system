import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/layout.dart';
import '../../core/theme.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../../widgets/ui.dart';

/// The badge shown beside a student: on the bus, a stop problem, or the last checkpoint today.
Widget rosterBadge(RosterStudent s, bool morning) {
  if (s.onBus) return CgBadge.success('On bus', icon: Icons.event_seat_rounded);
  if ((morning ? s.pickupStopIssue : s.dropStopIssue) != null) return CgBadge.error('Stop issue', icon: Icons.error_outline_rounded);
  return s.lastEventToday == null ? CgBadge.neutral('Not scanned') : CgBadge.neutral(checkpointLabel(s.lastEventToday));
}

/// Class and stop, or the stop problem when there is one.
String rosterSubtitle(RosterStudent s, bool morning) =>
    (morning ? s.pickupStopIssue : s.dropStopIssue) ??
    [if (s.grade != null) 'Class ${s.grade}', ?(morning ? s.pickupStopName : s.dropStopName)].join(' · ');

enum _Filter { all, onBus, notBoarded, stopIssue }

/// Every student on the driver's bus, with search and quick filters. Read-only: boarding is recorded on Verify.
class StudentsScreen extends StatefulWidget {
  const StudentsScreen({super.key});

  @override
  State<StudentsScreen> createState() => _StudentsScreenState();
}

class _StudentsScreenState extends State<StudentsScreen> {
  final _search = TextEditingController();
  _Filter _filter = _Filter.all;

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  bool _matches(RosterStudent s, bool morning) {
    final q = _search.text.trim().toLowerCase();
    if (q.isNotEmpty) {
      final stop = (morning ? s.pickupStopName : s.dropStopName) ?? '';
      if (!s.fullName.toLowerCase().contains(q) && !stop.toLowerCase().contains(q)) return false;
    }
    final issue = (morning ? s.pickupStopIssue : s.dropStopIssue) != null;
    return switch (_filter) {
      _Filter.all => true,
      _Filter.onBus => s.onBus,
      _Filter.notBoarded => !s.onBus && s.lastEventToday == null,
      _Filter.stopIssue => issue,
    };
  }

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final bus = app.bus;
    if (app.home == null) {
      return app.homeError != null ? CgPageBody(children: [StatusBanner.error(app.homeError!)]) : const Center(child: CircularProgressIndicator());
    }
    if (bus == null) {
      return const CgPageBody(
        children: [StatusBanner.warning('You are not assigned to a bus. Ask the school office to assign you as a bus driver.')],
      );
    }
    final morning = app.trip?.direction != TripDirection.fromSchool;
    final shown = bus.roster.where((s) => _matches(s, morning)).toList();
    final count = {
      _Filter.all: bus.roster.length,
      _Filter.onBus: bus.roster.where((s) => s.onBus).length,
      _Filter.notBoarded: bus.roster.where((s) => !s.onBus && s.lastEventToday == null).length,
      _Filter.stopIssue: bus.roster.where((s) => (morning ? s.pickupStopIssue : s.dropStopIssue) != null).length,
    };
    const labels = {_Filter.all: 'All', _Filter.onBus: 'On bus', _Filter.notBoarded: 'Not boarded', _Filter.stopIssue: 'Stop issue'};

    return RefreshIndicator(
      onRefresh: app.loadHome,
      child: CgPageBody(
        narrowMaxWidth: 760,
        wideMaxWidth: 960,
        children: [
          Text('${bus.busNumber} · ${bus.routeName ?? 'No route'}', style: CgText.small),
          const SizedBox(height: CgSpace.sm),
          TextField(
            key: const Key('student-search'),
            controller: _search,
            onChanged: (_) => setState(() {}),
            decoration: InputDecoration(
              hintText: 'Search by name or stop',
              prefixIcon: const Icon(Icons.search_rounded),
              suffixIcon: _search.text.isEmpty
                  ? null
                  : IconButton(tooltip: 'Clear', icon: const Icon(Icons.close_rounded), onPressed: () => setState(_search.clear)),
            ),
          ),
          const SizedBox(height: CgSpace.sm),
          Wrap(
            spacing: CgSpace.xs,
            runSpacing: CgSpace.xs,
            children: [
              for (final f in _Filter.values)
                ChoiceChip(label: Text('${labels[f]} (${count[f]})'), selected: _filter == f, onSelected: (_) => setState(() => _filter = f)),
            ],
          ),
          const SizedBox(height: CgSpace.md),
          CgCard(
            title: 'Students (${shown.length})',
            subtitle: morning ? 'Pickup stops' : 'Drop-off stops',
            padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.md, 0),
            child: shown.isEmpty
                ? Padding(
                    padding: const EdgeInsets.symmetric(vertical: CgSpace.md),
                    child: Text(bus.roster.isEmpty ? 'No students are assigned to this bus.' : 'No student matches.', style: CgText.small),
                  )
                : Column(
                    children: [
                      for (final (i, s) in shown.indexed)
                        CgRow(
                          divider: i != shown.length - 1,
                          leading: CgAvatar(name: s.fullName, size: 36),
                          title: s.fullName,
                          subtitle: rosterSubtitle(s, morning),
                          trailing: rosterBadge(s, morning),
                        ),
                    ],
                  ),
          ),
        ],
      ),
    );
  }
}
