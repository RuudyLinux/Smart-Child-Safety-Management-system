import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/theme.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';

/// First use on a phone: activation with the one-time code from the school office. Afterwards: password only, and
/// only on this activated phone. Same frame as the guardian app's sign-in: one centred column, plus a brand panel on
/// wide screens.
class SignInScreen extends StatefulWidget {
  const SignInScreen({super.key});

  @override
  State<SignInScreen> createState() => _SignInScreenState();
}

class _SignInScreenState extends State<SignInScreen> {
  final _form = GlobalKey<FormState>();
  final _code = TextEditingController();
  final _activation = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    for (final c in [_code, _activation, _password, _confirm]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit(AppState app) async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      if (app.status == AuthStatus.needsActivation) {
        await app.activate(_code.text, _activation.text, _password.text, 'Driver phone');
      } else {
        await app.signIn(_password.text);
      }
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  static String? _passwordRule(String? v) {
    if (v == null || v.length < 8) return 'At least 8 characters.';
    if (!RegExp('[A-Z]').hasMatch(v)) return 'Include an uppercase letter.';
    if (!RegExp('[0-9]').hasMatch(v)) return 'Include a digit.';
    return null;
  }

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final activating = app.status == AuthStatus.needsActivation;

    final form = Form(
      key: _form,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        if (app.notice != null) CgAlert(tone: CgTone.warning, title: app.notice!),
        if (_error != null) CgAlert(tone: CgTone.danger, title: _error!),
        if (activating) ...[
          TextFormField(
            controller: _code,
            decoration: const InputDecoration(labelText: 'Employee ID', prefixIcon: Icon(Icons.badge_outlined)),
            textInputAction: TextInputAction.next,
            validator: (v) => (v == null || v.trim().isEmpty) ? 'Enter your employee ID.' : null,
          ),
          const SizedBox(height: CgSpace.sm),
          TextFormField(
            controller: _activation,
            decoration: const InputDecoration(labelText: 'Activation code', hintText: 'XXXXX-XXXXX', prefixIcon: Icon(Icons.key_outlined)),
            textCapitalization: TextCapitalization.characters,
            validator: (v) => (v == null || v.trim().length < 10) ? 'Enter the 10-character code.' : null,
          ),
          const SizedBox(height: CgSpace.sm),
        ],
        TextFormField(
          controller: _password,
          obscureText: true,
          decoration: InputDecoration(labelText: activating ? 'Choose a password' : 'Password', prefixIcon: const Icon(Icons.lock_outline)),
          validator: activating ? _passwordRule : (v) => (v == null || v.isEmpty) ? 'Enter your password.' : null,
        ),
        if (activating) ...[
          const SizedBox(height: CgSpace.sm),
          TextFormField(
            controller: _confirm,
            obscureText: true,
            decoration: const InputDecoration(labelText: 'Repeat the password', prefixIcon: Icon(Icons.lock_outline)),
            validator: (v) => v != _password.text ? 'The passwords do not match.' : null,
          ),
        ],
        const SizedBox(height: CgSpace.lg),
        FilledButton(
          onPressed: _busy ? null : () => _submit(app),
          child: _busy
              ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
              : Text(activating ? 'Activate phone' : 'Sign in'),
        ),
        if (!activating) ...[
          const SizedBox(height: CgSpace.xs),
          TextButton(
            onPressed: _busy ? null : () => app.forgetPhone(),
            child: const Text('Use another account (needs a new activation code)', textAlign: TextAlign.center),
          ),
        ],
      ]),
    );

    return Scaffold(
      body: LayoutBuilder(builder: (context, c) {
        final wide = c.maxWidth >= 960;
        final column = SafeArea(
          child: Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.symmetric(horizontal: CgSpace.lg, vertical: CgSpace.xl),
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 440),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  if (!wide) ...[
                    const Align(alignment: Alignment.centerLeft, child: CgBrandMark(size: 44)),
                    const SizedBox(height: CgSpace.lg),
                  ],
                  Text(activating ? 'Activate this phone' : 'Welcome back', style: CgText.display),
                  const SizedBox(height: 6),
                  Text(
                    activating
                        ? 'Activate this phone with the one-time code from the school office.'
                        : 'Signed-in phone for ${app.employeeCode ?? 'your account'}.',
                    style: CgText.body.copyWith(color: CgColors.textMuted),
                  ),
                  const SizedBox(height: CgSpace.xl),
                  CgGlass(strong: true, padding: const EdgeInsets.all(CgSpace.xl), child: form),
                  const SizedBox(height: CgSpace.lg),
                  const Text(
                    'Forgot your password? Ask the school office for a new activation code; activating again sets a new password.',
                    textAlign: TextAlign.center,
                    style: CgText.small,
                  ),
                ]),
              ),
            ),
          ),
        );
        if (!wide) return column;
        return Row(children: [
          SizedBox(width: (c.maxWidth * 0.42).clamp(400.0, 560.0), child: const _BrandPanel()),
          Expanded(child: column),
        ]);
      }),
    );
  }
}

/// Wide screens only: what the driver app does, in three lines.
class _BrandPanel extends StatelessWidget {
  const _BrandPanel();

  static const _features = [
    (Icons.contactless_rounded, 'Student cards', 'Scan each student on and off the bus with the RFID reader.'),
    (Icons.face_retouching_natural_rounded, 'Guardian face check', 'At home stops the handover is recorded only for an authorised guardian.'),
    (Icons.gps_fixed_rounded, 'Live bus location', 'Parents and the school office see the bus while a trip is running.'),
  ];

  @override
  Widget build(BuildContext context) => Container(
        color: const Color(0xFF173E86),
        padding: const EdgeInsets.fromLTRB(48, 40, 48, 40),
        child: SafeArea(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            const CgBrandLockup(onDark: true, caption: 'Driver app'),
            const Spacer(),
            const Text(
              'Every student handed over safely, stop by stop.',
              style: TextStyle(color: Colors.white, fontSize: 30, height: 1.25, fontWeight: FontWeight.w700, letterSpacing: -0.6),
            ),
            const SizedBox(height: CgSpace.xxl),
            for (final f in _features)
              Padding(
                padding: const EdgeInsets.only(bottom: CgSpace.lg),
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Container(
                    width: 38,
                    height: 38,
                    decoration: BoxDecoration(
                      color: Colors.white.withValues(alpha: 0.1),
                      borderRadius: BorderRadius.circular(CgRadius.md),
                      border: Border.all(color: Colors.white.withValues(alpha: 0.16)),
                    ),
                    child: Icon(f.$1, color: Colors.white, size: 19),
                  ),
                  const SizedBox(width: CgSpace.md),
                  Expanded(
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(f.$2, style: const TextStyle(color: Colors.white, fontSize: 15, fontWeight: FontWeight.w600)),
                      const SizedBox(height: 2),
                      Text(f.$3, style: TextStyle(color: Colors.white.withValues(alpha: 0.75), fontSize: 13.5, height: 1.45)),
                    ]),
                  ),
                ]),
              ),
            const Spacer(),
            Text('For bus drivers activated by their school office.', style: TextStyle(color: Colors.white.withValues(alpha: 0.6), fontSize: 12.5)),
          ]),
        ),
      );
}
