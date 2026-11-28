import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/theme.dart';
import '../../state/app_state.dart';

/// First use on a phone: activation with the one-time code from the school office. Afterwards: password only, and
/// only on this activated phone.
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
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 440),
              child: Form(
                key: _form,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    const Icon(Icons.directions_bus_rounded, size: 56, color: CgColors.primary),
                    const SizedBox(height: 12),
                    Text('ChildGuard Driver', textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineSmall),
                    const SizedBox(height: 6),
                    Text(
                      activating
                          ? 'Activate this phone with the one-time code from the school office.'
                          : 'Signed-in phone for ${app.employeeCode ?? 'your account'}.',
                      textAlign: TextAlign.center,
                      style: const TextStyle(color: CgColors.textMuted),
                    ),
                    const SizedBox(height: 24),
                    if (app.notice != null) _Banner(app.notice!, CgColors.warningSoft, CgColors.warning, Icons.info_outline),
                    if (_error != null) _Banner(_error!, CgColors.dangerSoft, CgColors.danger, Icons.error_outline),
                    if (activating) ...[
                      TextFormField(
                        controller: _code,
                        decoration: const InputDecoration(labelText: 'Employee ID'),
                        textInputAction: TextInputAction.next,
                        validator: (v) => (v == null || v.trim().isEmpty) ? 'Enter your employee ID.' : null,
                      ),
                      const SizedBox(height: 12),
                      TextFormField(
                        controller: _activation,
                        decoration: const InputDecoration(labelText: 'Activation code', hintText: 'XXXXX-XXXXX'),
                        textCapitalization: TextCapitalization.characters,
                        validator: (v) => (v == null || v.trim().length < 10) ? 'Enter the 10-character code.' : null,
                      ),
                      const SizedBox(height: 12),
                    ],
                    TextFormField(
                      controller: _password,
                      obscureText: true,
                      decoration: InputDecoration(labelText: activating ? 'Choose a password' : 'Password'),
                      validator: activating ? _passwordRule : (v) => (v == null || v.isEmpty) ? 'Enter your password.' : null,
                    ),
                    if (activating) ...[
                      const SizedBox(height: 12),
                      TextFormField(
                        controller: _confirm,
                        obscureText: true,
                        decoration: const InputDecoration(labelText: 'Repeat the password'),
                        validator: (v) => v != _password.text ? 'The passwords do not match.' : null,
                      ),
                    ],
                    const SizedBox(height: 20),
                    FilledButton(
                      onPressed: _busy ? null : () => _submit(app),
                      child: _busy
                          ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                          : Text(activating ? 'Activate phone' : 'Sign in'),
                    ),
                    if (!activating) ...[
                      const SizedBox(height: 12),
                      TextButton(
                        onPressed: _busy ? null : () => app.forgetPhone(),
                        child: const Text('Use another account (needs a new activation code)'),
                      ),
                    ],
                    const SizedBox(height: 16),
                    const Text(
                      'Forgot your password? Ask the school office for a new activation code; activating again sets a new password.',
                      textAlign: TextAlign.center,
                      style: TextStyle(color: CgColors.textMuted, fontSize: 13),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _Banner extends StatelessWidget {
  final String text;
  final Color bg;
  final Color fg;
  final IconData icon;
  const _Banner(this.text, this.bg, this.fg, this.icon);

  @override
  Widget build(BuildContext context) => Container(
        margin: const EdgeInsets.only(bottom: 16),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(10)),
        child: Row(children: [Icon(icon, color: fg), const SizedBox(width: 10), Expanded(child: Text(text, style: TextStyle(color: fg)))]),
      );
}
