import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/theme.dart';
import '../../data/models.dart';
import '../../rfid/mock_rfid_reader.dart';
import '../../rfid/rfid_reader.dart';
import '../../state/app_state.dart';
import '../../widgets/ui.dart';
import 'face_burst_capture.dart';
import 'verify_controller.dart';

/// STUDENT RFID -> GUARDIAN FACE -> AUTOMATIC AUTHORIZATION, one student at a time. The two checks are separate stages
/// and the success screen appears only when the server has recorded the checkpoint.
class VerifyScreen extends StatefulWidget {
  final Trip trip;
  final DriverBus bus;
  const VerifyScreen({super.key, required this.trip, required this.bus});

  @override
  State<VerifyScreen> createState() => _VerifyScreenState();
}

class _VerifyScreenState extends State<VerifyScreen> {
  late final VerifyController _c;
  late RfidReader _reader;
  late final List<RfidReader> _readers;
  TripStop? _stop;
  RfidAvailability? _availability;
  String? _readError;
  bool _waiting = false;
  final _mockUid = TextEditingController();

  @override
  void initState() {
    super.initState();
    _c = VerifyController(context.read<AppState>().api, tripId: widget.trip.tripId)..addListener(_changed);
    _readers = context.read<RfidReaderFactory>().available;
    _reader = _readers.first;
    final stops = widget.bus.stops;
    // Morning trips usually start at the first home stop, afternoon trips at the school.
    _stop = stops.isEmpty
        ? null
        : widget.trip.direction == TripDirection.fromSchool
            ? stops.firstWhere((s) => s.isSchool, orElse: () => stops.first)
            : stops.firstWhere((s) => !s.isSchool, orElse: () => stops.first);
    _checkReader();
  }

  void _changed() => setState(() {});

  Future<void> _checkReader() async {
    final a = await _reader.availability();
    if (mounted) setState(() => _availability = a);
  }

  Future<void> _readCard() async {
    final stop = _stop;
    if (stop == null) return;
    setState(() {
      _readError = null;
      _waiting = true;
    });
    try {
      final tag = await _reader.readOnce();
      if (mounted) setState(() => _waiting = false);
      if (tag == null || !mounted) return;
      await _c.submitCard(tag.uid, stop.stopId);
    } on RfidReadException catch (e) {
      setState(() {
        _readError = e.message;
        _waiting = false;
      });
    }
  }

  @override
  void dispose() {
    _reader.cancel();
    _c.removeListener(_changed);
    _c.dispose();
    _mockUid.dispose();
    super.dispose();
  }

  Future<void> _done() async {
    _c.reset();
    await context.read<AppState>().loadHome();
  }

  @override
  Widget build(BuildContext context) {
    final h = _c.handover;
    return Scaffold(
      appBar: AppBar(title: const Text('Verify student')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        _Stages(stage: _c.stage, needsFace: h?.requiresGuardianFace ?? (_stop != null && !_stop!.isSchool)),
        const SizedBox(height: 12),
        _stopPicker(),
        const SizedBox(height: 12),
        if (h != null) _StudentCard(h),
        const SizedBox(height: 12),
        ..._stageBody(h),
      ]),
    );
  }

  Widget _stopPicker() {
    final busy = _c.stage != VerifyStage.ready;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: DropdownButtonFormField<int>(
          initialValue: _stop?.stopId,
          decoration: const InputDecoration(labelText: 'Current stop', border: InputBorder.none, filled: false),
          items: [
            for (final s in widget.bus.stops)
              DropdownMenuItem(value: s.stopId, child: Text('${s.sequence}. ${s.name}${s.isSchool ? '  · school stop (card only)' : ''}')),
          ],
          onChanged: busy ? null : (id) => setState(() => _stop = widget.bus.stops.firstWhere((s) => s.stopId == id)),
        ),
      ),
    );
  }

  List<Widget> _stageBody(Handover? h) {
    switch (_c.stage) {
      case VerifyStage.ready:
        return _cardStage();
      case VerifyStage.checkingCard:
        return const [_Working('Checking the card with the school server…')];
      case VerifyStage.awaitingFace:
        return [
          const StatusBanner.info('Card accepted. Now verify the guardian handing over or receiving the student.'),
          if (_c.lastFace != null) StatusBanner.warning('${_c.lastFace!.message} Attempts left: ${h?.faceAttemptsLeft ?? 0}.'),
          if (h != null && h.expectedGuardians.isNotEmpty)
            Text('Authorised: ${h.expectedGuardians.map((g) => g.relationship == null ? g.fullName : '${g.fullName} (${g.relationship})').join(', ')}',
                style: const TextStyle(color: CgColors.textMuted)),
          const SizedBox(height: 12),
          FilledButton.icon(onPressed: _c.beginFace, icon: const Icon(Icons.face), label: const Text('Scan guardian face')),
          const SizedBox(height: 8),
          OutlinedButton(onPressed: _done, child: const Text('Cancel this student')),
        ];
      case VerifyStage.capturingFace:
        return [
          FaceBurstCapture(
            challenge: _c.challenge!,
            onCaptured: _c.submitFace,
            onCancel: _c.cancelFace,
          ),
        ];
      case VerifyStage.checkingFace:
        return const [_Working('Verifying the guardian with the school server…')];
      case VerifyStage.authorized:
        return [
          _Result.success(h!),
          const SizedBox(height: 12),
          FilledButton(onPressed: _done, child: const Text('Next student')),
        ];
      case VerifyStage.rejected:
        return [
          _Result.failure(h!),
          const SizedBox(height: 12),
          FilledButton(onPressed: _done, child: const Text('Back to scanning')),
        ];
      case VerifyStage.error:
        return [
          StatusBanner.error('${_c.error}\nNothing was recorded. Try again.'),
          FilledButton.icon(onPressed: _c.retry, icon: const Icon(Icons.refresh), label: const Text('Try again')),
          const SizedBox(height: 8),
          OutlinedButton(onPressed: _done, child: const Text('Cancel')),
        ];
    }
  }

  List<Widget> _cardStage() {
    final mock = _reader is MockRfidReader ? _reader as MockRfidReader : null;
    return [
      if (_readers.length > 1)
        SegmentedButton<RfidReader>(
          segments: [
            for (final r in _readers)
              ButtonSegment(
                  value: r,
                  label: Text(switch (r.kind) {
                    RfidReaderKind.developmentMock => 'Dev reader',
                    RfidReaderKind.usb => 'USB',
                    RfidReaderKind.bluetooth => 'Bluetooth',
                    RfidReaderKind.phoneNfc => 'NFC',
                  })),
          ],
          selected: {_reader},
          onSelectionChanged: (s) {
            _reader.cancel();
            setState(() {
              _reader = s.first;
              _availability = null;
            });
            _checkReader();
          },
        ),
      const SizedBox(height: 12),
      if (mock != null) const StatusBanner.warning('DEVELOPMENT READER. Typed UIDs are not physical card reads. Never use this for real trips.'),
      if (_availability == RfidAvailability.disabled) const StatusBanner.warning('NFC is turned off. Turn it on in the phone settings.'),
      if (_availability == RfidAvailability.unsupported) const StatusBanner.error('This phone cannot read cards with this reader.'),
      if (_readError != null) StatusBanner.error(_readError!),
      Card(
        child: Padding(
          padding: const EdgeInsets.all(20),
          child: Column(children: [
            const Icon(Icons.contactless, size: 64, color: CgColors.primary),
            const SizedBox(height: 8),
            Text(
                mock != null
                    ? 'Type a card UID'
                    : _reader.kind == RfidReaderKind.usb
                        ? 'Press Scan, then tap the student card on the USB reader'
                        : 'Hold the student card near the phone',
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 16),
            if (mock != null) ...[
              TextField(controller: _mockUid, decoration: const InputDecoration(labelText: 'Card UID (development)')),
              const SizedBox(height: 8),
              FilledButton(
                onPressed: _stop == null
                    ? null
                    : () {
                        _readCard();
                        mock.present(_mockUid.text);
                      },
                child: const Text('Use this UID'),
              ),
            ] else
              FilledButton.icon(
                onPressed: _stop == null || _availability != RfidAvailability.ready || _waiting ? null : _readCard,
                icon: Icon(_reader.kind == RfidReaderKind.usb ? Icons.usb : Icons.nfc),
                label: Text(_waiting ? 'Waiting for the card…' : 'Scan student card'),
              ),
          ]),
        ),
      ),
    ];
  }
}

class _Stages extends StatelessWidget {
  final VerifyStage stage;
  final bool needsFace;
  const _Stages({required this.stage, required this.needsFace});

  @override
  Widget build(BuildContext context) {
    final rfidDone = stage.index >= VerifyStage.awaitingFace.index && stage != VerifyStage.error;
    final faceDone = stage == VerifyStage.authorized;
    final failed = stage == VerifyStage.rejected;
    Widget step(int n, String label, bool done, bool active, {bool skipped = false}) => Expanded(
          child: Column(children: [
            CircleAvatar(
              radius: 16,
              backgroundColor: failed && active ? CgColors.danger : done ? CgColors.success : active ? CgColors.primary : CgColors.border,
              child: Icon(failed && active ? Icons.close : done ? Icons.check : Icons.circle, size: done || (failed && active) ? 18 : 8, color: Colors.white),
            ),
            const SizedBox(height: 4),
            Text(skipped ? '$label\n(not needed)' : label, textAlign: TextAlign.center, style: const TextStyle(fontSize: 12)),
          ]),
        );
    return Card(
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 12),
        child: Row(children: [
          step(1, 'Student RFID', rfidDone, stage == VerifyStage.ready || stage == VerifyStage.checkingCard || (failed && !rfidDone)),
          const Icon(Icons.arrow_forward, color: CgColors.textMuted, size: 18),
          step(2, 'Guardian face', faceDone && needsFace, needsFace && (stage == VerifyStage.awaitingFace || stage == VerifyStage.capturingFace || stage == VerifyStage.checkingFace), skipped: !needsFace),
          const Icon(Icons.arrow_forward, color: CgColors.textMuted, size: 18),
          step(3, 'Authorization', faceDone, faceDone || (failed && rfidDone)),
        ]),
      ),
    );
  }
}

class _StudentCard extends StatelessWidget {
  final Handover h;
  const _StudentCard(this.h);

  @override
  Widget build(BuildContext context) => Card(
        child: ListTile(
          leading: const CircleAvatar(child: Icon(Icons.person)),
          title: Text(h.studentName ?? 'Unknown card'),
          subtitle: Text([
            if (h.grade != null) 'Class ${h.grade}',
            'Card ${h.maskedCardUid}',
            if (h.eventType != null) checkpointLabel(h.eventType),
          ].join(' · ')),
        ),
      );
}

class _Working extends StatelessWidget {
  final String text;
  const _Working(this.text);

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.all(32),
        child: Column(children: [const CircularProgressIndicator(), const SizedBox(height: 16), Text(text, textAlign: TextAlign.center)]),
      );
}

class _Result extends StatelessWidget {
  final Handover h;
  final bool ok;
  const _Result.success(this.h) : ok = true;
  const _Result.failure(this.h) : ok = false;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.all(20),
        decoration: BoxDecoration(color: ok ? CgColors.successSoft : CgColors.dangerSoft, borderRadius: BorderRadius.circular(16)),
        child: Column(children: [
          Icon(ok ? Icons.verified : Icons.block, size: 56, color: ok ? CgColors.success : CgColors.danger),
          const SizedBox(height: 8),
          Text(ok ? '${checkpointLabel(h.eventType)} recorded' : 'Not authorised',
              style: TextStyle(fontSize: 20, fontWeight: FontWeight.w700, color: ok ? CgColors.success : CgColors.danger)),
          const SizedBox(height: 6),
          if (ok && h.guardianName != null) Text('Guardian verified: ${h.guardianName}${h.guardianRelationship == null ? '' : ' (${h.guardianRelationship})'}'),
          if (ok && h.guardianName == null) const Text('School stop: card verified.'),
          if (ok && h.eventTime != null) Text('at ${formatTime(h.eventTime!)}', style: const TextStyle(color: CgColors.textMuted)),
          if (!ok) Text(h.message ?? 'Refused by the server.', textAlign: TextAlign.center),
        ]),
      );
}
