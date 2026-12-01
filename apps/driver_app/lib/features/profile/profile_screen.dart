import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/layout.dart';
import '../../router.dart';
import '../../core/theme.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import 'change_password_screen.dart';

/// The driver's own record as the school office keeps it. Read-only: there is nothing to edit here, only the
/// password and signing out.
class ProfileScreen extends StatefulWidget {
  /// Inside the menu (the Profile section): the menu's top bar replaces this screen's own.
  final bool embedded;
  const ProfileScreen({super.key, this.embedded = false});

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  DriverProfile? _profile;
  String? _error;
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final p = await context.read<AppState>().api.profile();
      if (mounted) setState(() => _profile = p);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _changePassword() async {
    final changed = await openPage<bool>(context, Paths.changePassword, () => const ChangePasswordScreen());
    if (changed == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Password changed.')));
    }
  }

  Future<void> _signOut() async {
    final navigator = Navigator.of(context);
    await context.read<AppState>().signOut();
    navigator.popUntil((r) => r.isFirst);
  }

  static String _date(DateTime? d) => d == null ? '—' : DateFormat('d MMM yyyy').format(d);

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final p = _profile;
    final name = p?.fullName ?? app.driverName ?? app.home?.fullName ?? 'Driver';
    final code = p?.employeeCode ?? app.employeeCode ?? app.home?.employeeCode;
    final photo = p != null && p.hasPhoto ? app.client.url('/api/driver/profile/photo') : null;

    final twoColumns = CgLayout.useTwoColumns(context);
    final details = <Widget>[
      if (_loading && p == null)
        const Padding(padding: EdgeInsets.all(CgSpace.xl), child: Center(child: CircularProgressIndicator()))
      else if (p == null)
        CgAlert(
          tone: CgTone.warning,
          title: 'Your other details could not be loaded.',
          message: _error,
          action: TextButton.icon(
            style: TextButton.styleFrom(padding: EdgeInsets.zero, foregroundColor: CgColors.warning),
            onPressed: _load,
            icon: const Icon(Icons.refresh_rounded, size: 16),
            label: const Text('Try again'),
          ),
        )
      else ..._details(p),
    ];

    return Scaffold(
      appBar: widget.embedded ? null : AppBar(title: const Text('My profile')),
      body: RefreshIndicator(
        onRefresh: _load,
        // Computers and phones held sideways: who and account actions on the left, the record on the right.
        child: CgPageBody(children: [
          CgSplit(
            startFlex: 2,
            endFlex: 3,
            start: [
              CgGlass(
                padding: const EdgeInsets.fromLTRB(CgSpace.lg, CgSpace.xl, CgSpace.lg, CgSpace.lg),
                child: Column(children: [
                  CgAvatar(name: name, photoUrl: photo, headers: app.client.authHeaders, size: 88),
                  const SizedBox(height: CgSpace.md),
                  Text(name, textAlign: TextAlign.center, style: CgText.h2),
                  if (code != null) ...[const SizedBox(height: 2), Text('ID $code', style: CgText.small)],
                  const SizedBox(height: CgSpace.sm),
                  CgBadge.primary('Bus driver', icon: Icons.directions_bus_rounded),
                ]),
              ),
              const SizedBox(height: CgSpace.md),
              if (!twoColumns) ...details,
              const CgAlert(
                tone: CgTone.info,
                icon: Icons.admin_panel_settings_outlined,
                title: 'Details are managed by the school office.',
                message: 'If anything here is wrong, ask the office to correct it.',
              ),
              CgCard(
                title: 'Security',
                padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.sm, 0),
                child: CgRow(
                  divider: false,
                  leading: const CgIconTile(icon: Icons.lock_outline_rounded, color: CgColors.primaryDeep, background: CgColors.primarySoft, size: 36),
                  title: 'Change password',
                  subtitle: 'Used with this activated phone only',
                  onTap: _changePassword,
                ),
              ),
              OutlinedButton.icon(
                style: OutlinedButton.styleFrom(foregroundColor: CgColors.errorText, side: const BorderSide(color: CgColors.errorBorder)),
                icon: const Icon(Icons.logout_rounded, size: 18),
                label: const Text('Sign out'),
                onPressed: _signOut,
              ),
            ],
            end: [if (twoColumns) ...details],
          ),
          const SizedBox(height: CgSpace.xl),
        ]),
      ),
    );
  }

  List<Widget> _details(DriverProfile p) {
    final licence = licenceState(p.licenseExpiresOn, DateTime.now());
    return [
      CgCard(
        title: 'Bus',
        child: p.buses.isEmpty
            ? const Text('No bus assigned', style: CgText.bodyStrong)
            : CgDefList([
                for (final b in p.buses)
                  (
                    b.busNumber,
                    Text([if (b.registrationNumber != null) b.registrationNumber!, b.routeName ?? 'No route'].join(' · '),
                        style: CgText.bodyStrong),
                  ),
              ]),
      ),
      CgCard(
        title: 'Contact',
        child: CgDefList([
          CgDefList.text('Phone', p.phone),
          CgDefList.text('Email', p.email),
          CgDefList.text('Address', p.address),
        ]),
      ),
      CgCard(
        title: 'Driving licence',
        trailing: switch (licence) {
          'expired' => CgBadge.error('Expired', icon: Icons.error_outline_rounded),
          'soon' => CgBadge.warning('Expires soon', icon: Icons.schedule_rounded),
          _ => null,
        },
        child: CgDefList([
          CgDefList.text('Number', p.licenseNumber),
          CgDefList.text('Category', p.licenseCategory),
          CgDefList.text('Valid until', p.licenseExpiresOn == null ? null : _date(p.licenseExpiresOn)),
        ]),
      ),
      CgCard(
        title: 'Work',
        child: CgDefList([
          CgDefList.text('Joined', p.joinedOn == null ? null : _date(p.joinedOn)),
          CgDefList.text(
              'Emergency contact',
              [p.emergencyContactName, p.emergencyContactPhone].whereType<String>().where((s) => s.isNotEmpty).join(' · ')),
        ]),
      ),
    ];
  }
}
