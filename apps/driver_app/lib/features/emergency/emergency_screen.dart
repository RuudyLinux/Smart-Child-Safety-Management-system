import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../core/theme.dart';
import '../../data/emergency.dart';
import '../../location/location_source.dart';
import '../../location/location_tracker.dart';
import '../../state/app_state.dart';
import '../../widgets/ui.dart';
import 'emergency_controller.dart';

/// Emergency / SOS. Calling 112 always comes first; the report alerts the school office at once.
class EmergencyScreen extends StatefulWidget {
  const EmergencyScreen({super.key});

  @override
  State<EmergencyScreen> createState() => _EmergencyScreenState();
}

class _EmergencyScreenState extends State<EmergencyScreen> {
  late final EmergencyController _c;
  EmergencyKind? _kind;
  final _text = TextEditingController();

  @override
  void initState() {
    super.initState();
    final app = context.read<AppState>();
    final tracker = app.tracker;
    _c = EmergencyController(app.api, position: () => bestPosition(tracker))..addListener(() => setState(() {}));
  }

  /// The tracker's last fix if it is under 2 minutes old, else a fresh one from the phone (if allowed).
  static Future<GpsFix?> bestPosition(LocationTracker? tracker) async {
    final last = tracker?.lastFix;
    if (last != null && DateTime.now().toUtc().difference(last.recordedAt.toUtc()) < const Duration(minutes: 2)) return last;
    return tracker?.source.currentFix();
  }

  @override
  void dispose() {
    _c.dispose();
    _text.dispose();
    super.dispose();
  }

  Future<void> _call112() async {
    final ok = await launchUrl(Uri.parse('tel:112'));
    if (!ok && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Could not open the phone app. Dial 112 directly.')));
    }
  }

  Future<void> _confirmAndSend() async {
    final kind = _kind;
    if (kind == null) return;
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: Text('Send "${kind.label}" to the school?'),
        content: const Text('Every school administrator is alerted at once, and guardians of the students on the bus are told the school is handling it.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancel')),
          FilledButton(style: FilledButton.styleFrom(backgroundColor: CgColors.danger), onPressed: () => Navigator.pop(c, true), child: const Text('Send now')),
        ],
      ),
    );
    if (ok == true) await _c.send(kind, _text.text);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Emergency')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Container(
          padding: const EdgeInsets.all(16),
          decoration: BoxDecoration(color: CgColors.dangerSoft, borderRadius: BorderRadius.circular(14)),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            const Text('If anyone is in danger, call 112 now.', style: TextStyle(color: CgColors.danger, fontWeight: FontWeight.w700, fontSize: 16)),
            const SizedBox(height: 10),
            FilledButton.icon(
              key: const Key('call-112'),
              style: FilledButton.styleFrom(backgroundColor: CgColors.danger),
              onPressed: _call112,
              icon: const Icon(Icons.call),
              label: const Text('Call 112'),
            ),
          ]),
        ),
        const SizedBox(height: 16),
        ..._body(),
      ]),
    );
  }

  List<Widget> _body() {
    switch (_c.stage) {
      case EmergencyStage.editing:
      case EmergencyStage.failed:
        return [
          if (_c.stage == EmergencyStage.failed && _c.error != null) StatusBanner.error(_c.error!),
          const SectionTitle('What happened?'),
          Wrap(spacing: 8, runSpacing: 8, children: [
            for (final k in EmergencyKind.values)
              ChoiceChip(
                key: Key('kind-${k.apiName}'),
                label: Text(k.label),
                selected: _kind == k,
                onSelected: (_) => setState(() => _kind = k),
              ),
          ]),
          const SizedBox(height: 12),
          TextField(
            controller: _text,
            maxLength: 1000,
            maxLines: 3,
            decoration: InputDecoration(
              labelText: _kind == EmergencyKind.other ? 'Describe what happened (required)' : 'Details (optional)',
            ),
          ),
          const Text('Your current position is sent with the report when the phone has one.', style: TextStyle(color: CgColors.textMuted)),
          const SizedBox(height: 12),
          FilledButton.icon(
            key: const Key('send-emergency'),
            style: FilledButton.styleFrom(backgroundColor: CgColors.danger),
            onPressed: _kind == null ? null : _confirmAndSend,
            icon: const Icon(Icons.campaign),
            label: const Text('Send emergency to the school'),
          ),
        ];
      case EmergencyStage.sending:
        return const [Padding(padding: EdgeInsets.all(32), child: Center(child: Column(children: [CircularProgressIndicator(), SizedBox(height: 12), Text('Sending to the school…')])))];
      case EmergencyStage.retrying:
        return [
          StatusBanner.warning('NOT SENT YET: ${_c.error ?? 'no connection'}.\nThe app keeps trying every 10 seconds (attempt ${_c.attempts}). Keep it open, or call the school.'),
          FilledButton.icon(onPressed: _c.retry, icon: const Icon(Icons.refresh), label: const Text('Try again now')),
        ];
      case EmergencyStage.sent:
        final r = _c.report!;
        final (text, bg, fg) = switch (r.status) {
          'Acknowledged' => ('The school has acknowledged it and is handling it.', CgColors.successSoft, CgColors.success),
          'Resolved' => ('The school marked it resolved${r.resolution == null ? '' : ': ${r.resolution}'}.', CgColors.successSoft, CgColors.success),
          _ => ('Sent. The school has been alerted; waiting for someone to acknowledge it.', CgColors.infoSoft, CgColors.info),
        };
        return [
          Container(
            key: const Key('emergency-sent'),
            padding: const EdgeInsets.all(16),
            decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(14)),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text('Emergency report #${r.emergencyId} · bus ${r.busNumber}', style: TextStyle(color: fg, fontWeight: FontWeight.w700)),
              const SizedBox(height: 6),
              Text(text, style: TextStyle(color: fg)),
              if (r.receivedAt != null) Text('Received ${formatTime(r.receivedAt!)}', style: const TextStyle(color: CgColors.textMuted)),
            ]),
          ),
          const SizedBox(height: 12),
          OutlinedButton.icon(onPressed: _c.refresh, icon: const Icon(Icons.refresh), label: const Text('Check status')),
          const SizedBox(height: 8),
          TextButton(onPressed: () => setState(_c.reset), child: const Text('Report another emergency')),
        ];
    }
  }
}
