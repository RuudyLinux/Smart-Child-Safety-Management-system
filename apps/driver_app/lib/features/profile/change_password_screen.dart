import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/password_rule.dart';
import '../../core/theme.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';

/// Changes the driver's password. Pops with `true` once the server has accepted it.
class ChangePasswordScreen extends StatefulWidget {
  const ChangePasswordScreen({super.key});

  @override
  State<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends State<ChangePasswordScreen> {
  final _form = GlobalKey<FormState>();
  final _current = TextEditingController();
  final _next = TextEditingController();
  final _repeat = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    for (final c in [_current, _next, _repeat]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<AppState>().api.changePassword(_current.text, _next.text);
      if (mounted) Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Change password')),
        body: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 480),
            child: ListView(padding: const EdgeInsets.all(CgSpace.md), children: [
              CgGlass(
                padding: const EdgeInsets.all(CgSpace.lg),
                child: Form(
                  key: _form,
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    if (_error != null) CgAlert(tone: CgTone.danger, title: _error!),
                    TextFormField(
                      controller: _current,
                      obscureText: true,
                      decoration: const InputDecoration(labelText: 'Current password', prefixIcon: Icon(Icons.lock_outline)),
                      validator: (v) => (v == null || v.isEmpty) ? 'Enter your current password.' : null,
                    ),
                    const SizedBox(height: CgSpace.sm),
                    TextFormField(
                      controller: _next,
                      obscureText: true,
                      decoration: const InputDecoration(
                          labelText: 'New password',
                          helperText: '8 or more characters, with an uppercase letter and a digit',
                          prefixIcon: Icon(Icons.lock_reset_outlined)),
                      validator: passwordRule,
                    ),
                    const SizedBox(height: CgSpace.sm),
                    TextFormField(
                      controller: _repeat,
                      obscureText: true,
                      decoration: const InputDecoration(labelText: 'Repeat the new password', prefixIcon: Icon(Icons.lock_reset_outlined)),
                      validator: (v) => v != _next.text ? 'The passwords do not match.' : null,
                    ),
                    const SizedBox(height: CgSpace.lg),
                    FilledButton(
                      onPressed: _busy ? null : _submit,
                      child: _busy
                          ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                          : const Text('Change password'),
                    ),
                  ]),
                ),
              ),
            ]),
          ),
        ),
      );
}
