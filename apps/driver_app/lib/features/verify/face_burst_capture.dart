import 'dart:async';
import 'dart:convert';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../data/models.dart';

/// One prompt of the head-turn sequence shown to the guardian.
class LivePrompt {
  final String text;
  final int ms;
  const LivePrompt(this.text, this.ms);
}

/// The prompts for a challenge: look straight, then each requested turn with a return to centre (same pacing as the
/// school's desk check, so the server's liveness thresholds apply unchanged).
List<LivePrompt> planPrompts(List<String> steps) {
  if (steps.isEmpty) return const [LivePrompt('Look straight at the camera and hold still', 2600)];
  final plan = <LivePrompt>[const LivePrompt('Look straight at the camera', 1500)];
  for (var i = 0; i < steps.length; i++) {
    final left = steps[i] == 'turn_left';
    plan.add(LivePrompt('Slowly turn your head to YOUR ${left ? 'LEFT ←' : 'RIGHT →'}', 2200));
    plan.add(LivePrompt(i == steps.length - 1 ? 'Face the camera again' : 'Now face the camera again', i == steps.length - 1 ? 700 : 900));
  }
  return plan;
}

/// How many frames to take, within the server's limits.
int targetFrames(LiveChallenge c) => 10.clamp(c.minFrames, c.maxFrames);

/// The server accepts at most 700 000 base64 characters per frame and 4 000 000 in total. Drops evenly spaced frames
/// (never the first or last) until the burst fits; null when it cannot fit with at least [minFrames] frames.
List<LiveFrame>? fitToBudget(List<LiveFrame> frames, int minFrames, {int perFrame = 700000, int total = 3900000}) {
  if (frames.any((f) => f.imageBase64.length > perFrame)) return null;
  final kept = List<LiveFrame>.of(frames);
  int size() => kept.fold(0, (s, f) => s + f.imageBase64.length);
  while (size() > total && kept.length > minFrames) {
    kept.removeAt(kept.length ~/ 2);
  }
  return size() <= total ? kept : null;
}

/// Live camera capture of the guardian following the challenge prompts. Only the frames of this one burst leave the
/// phone, straight to the server; nothing is saved on the phone and no gallery image can be used.
class FaceBurstCapture extends StatefulWidget {
  final LiveChallenge challenge;
  final void Function(List<LiveFrame> frames) onCaptured;
  final VoidCallback onCancel;

  const FaceBurstCapture({super.key, required this.challenge, required this.onCaptured, required this.onCancel});

  @override
  State<FaceBurstCapture> createState() => _FaceBurstCaptureState();
}

class _FaceBurstCaptureState extends State<FaceBurstCapture> {
  CameraController? _camera;
  List<CameraDescription> _cameras = const [];
  int _cameraIndex = 0;
  String? _error;
  bool _running = false;
  String _prompt = 'Ask the guardian to face the camera, then press Start.';
  int _taken = 0;

  @override
  void initState() {
    super.initState();
    _open();
  }

  Future<void> _open({int? index}) async {
    try {
      _cameras = _cameras.isEmpty ? await availableCameras() : _cameras;
      if (_cameras.isEmpty) {
        setState(() => _error = 'This phone has no camera available.');
        return;
      }
      // The driver points the phone at the guardian: prefer the rear camera.
      _cameraIndex = index ?? _cameras.indexWhere((c) => c.lensDirection == CameraLensDirection.back).clamp(0, _cameras.length - 1);
      final old = _camera;
      _camera = null;
      await old?.dispose();
      final controller = CameraController(_cameras[_cameraIndex], ResolutionPreset.medium, enableAudio: false, imageFormatGroup: ImageFormatGroup.jpeg);
      await controller.initialize();
      if (!mounted) {
        await controller.dispose();
        return;
      }
      setState(() {
        _camera = controller;
        _error = null;
      });
    } on CameraException catch (e) {
      setState(() => _error = e.code == 'CameraAccessDenied'
          ? 'Camera permission was refused. Allow the camera for ChildGuard Driver in the phone settings.'
          : 'The camera could not start (${e.code}).');
    }
  }

  Future<void> _run() async {
    final cam = _camera;
    if (cam == null || _running) return;
    setState(() {
      _running = true;
      _taken = 0;
    });
    final plan = planPrompts(widget.challenge.steps);
    final totalMs = plan.fold<int>(0, (s, p) => s + p.ms);
    final want = targetFrames(widget.challenge);
    final interval = Duration(milliseconds: (totalMs / want).floor());
    final frames = <LiveFrame>[];
    final clock = Stopwatch()..start();

    var elapsed = 0;
    final promptTimers = <Timer>[];
    for (final p in plan) {
      final at = elapsed;
      promptTimers.add(Timer(Duration(milliseconds: at), () {
        if (mounted) setState(() => _prompt = p.text);
      }));
      elapsed += p.ms;
    }

    try {
      while (clock.elapsedMilliseconds < totalMs && frames.length < widget.challenge.maxFrames) {
        final started = clock.elapsedMilliseconds;
        final shot = await cam.takePicture();
        final bytes = await shot.readAsBytes();
        frames.add(LiveFrame(base64Encode(bytes), started));
        if (mounted) setState(() => _taken = frames.length);
        final wait = interval.inMilliseconds - (clock.elapsedMilliseconds - started);
        if (wait > 0) await Future<void>.delayed(Duration(milliseconds: wait));
      }
    } on CameraException catch (e) {
      for (final t in promptTimers) {
        t.cancel();
      }
      setState(() {
        _running = false;
        _error = 'The camera stopped (${e.code}). Try again.';
      });
      return;
    }
    for (final t in promptTimers) {
      t.cancel();
    }
    if (!mounted) return;
    if (frames.length < widget.challenge.minFrames || clock.elapsedMilliseconds < widget.challenge.minSeconds * 1000) {
      setState(() {
        _running = false;
        _error = 'The camera delivered too few pictures (${frames.length}). Hold the phone steady and try again.';
      });
      return;
    }
    final fitted = fitToBudget(frames, widget.challenge.minFrames);
    if (fitted == null) {
      setState(() {
        _running = false;
        _error = 'The pictures are too large to send. Move to better light and try again.';
      });
      return;
    }
    widget.onCaptured(fitted);
  }

  @override
  void dispose() {
    _camera?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final cam = _camera;
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      AspectRatio(
        aspectRatio: 3 / 4,
        child: ClipRRect(
          borderRadius: BorderRadius.circular(16),
          child: Container(
            color: Colors.black,
            child: cam != null && cam.value.isInitialized
                ? Stack(fit: StackFit.expand, children: [
                    CameraPreview(cam),
                    Positioned(
                      left: 12,
                      right: 12,
                      bottom: 12,
                      child: Container(
                        padding: const EdgeInsets.all(12),
                        decoration: BoxDecoration(color: Colors.black.withValues(alpha: 0.6), borderRadius: BorderRadius.circular(12)),
                        child: Text(_prompt, textAlign: TextAlign.center, style: const TextStyle(color: Colors.white, fontSize: 18, fontWeight: FontWeight.w600)),
                      ),
                    ),
                  ])
                : Center(child: _error == null ? const CircularProgressIndicator() : const Icon(Icons.no_photography, color: Colors.white54, size: 48)),
          ),
        ),
      ),
      const SizedBox(height: 12),
      if (_error != null) Text(_error!, style: const TextStyle(color: CgColors.errorText)),
      if (_running) Text('Recording… $_taken pictures', textAlign: TextAlign.center, style: const TextStyle(color: CgColors.textMuted)),
      const SizedBox(height: 8),
      FilledButton.icon(
        onPressed: cam == null || _running ? null : _run,
        icon: const Icon(Icons.face_retouching_natural),
        label: const Text('Start live check'),
      ),
      const SizedBox(height: 8),
      Row(children: [
        if (_cameras.length > 1)
          Expanded(
            child: OutlinedButton.icon(
              onPressed: _running ? null : () => _open(index: (_cameraIndex + 1) % _cameras.length),
              icon: const Icon(Icons.cameraswitch_outlined),
              label: const Text('Switch camera'),
            ),
          ),
        if (_cameras.length > 1) const SizedBox(width: 8),
        Expanded(child: OutlinedButton(onPressed: _running ? null : widget.onCancel, child: const Text('Cancel'))),
      ]),
    ]);
  }
}
