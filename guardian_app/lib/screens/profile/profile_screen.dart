import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import '../../core/api_client.dart';
import '../../core/responsive.dart';
import '../../core/theme.dart';
import '../../providers/auth_provider.dart';
import '../../widgets/cg_avatar.dart';
import '../../widgets/cg_glass.dart';
import '../../widgets/cg_states.dart';
import '../../widgets/cg_ui.dart';
import '../notifications/notifications_screen.dart';
import '../auth/login_screen.dart';
import '../home/student_detail_screen.dart';
import 'change_password_screen.dart';

class ProfileScreen extends StatefulWidget {
  /// True when shown as a bottom-nav tab rather than pushed from elsewhere.
  /// Reserved for layout differences between the two contexts.
  final bool embedded;
  const ProfileScreen({this.embedded = false, super.key});

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  Future<void> _forgetTrustedPhones() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Ask for the code again?'),
        content: const Text(
            'Every phone you have signed in on, including this one, will need the emailed code at its next sign-in. '
            'Do this if a phone was lost or shared.'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(dialogContext, false), child: const Text('Cancel')),
          TextButton(onPressed: () => Navigator.pop(dialogContext, true), child: const Text('Yes, ask again')),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;
    try {
      await context.read<AuthProvider>().api.forgetTrustedDevices();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Done. The next sign-in on each phone needs the emailed code.')));
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } catch (_) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Could not reach the server. Try again.')));
    }
  }

  @override
  Widget build(BuildContext context) {
    final auth = context.watch<AuthProvider>();
    final profile = auth.profile;

    return Scaffold(
      appBar: widget.embedded ? null : AppBar(title: const Text('Profile')),
      body: profile == null
          ? const CgLoadingState()
          : SafeArea(
              bottom: false,
              child: CgPage(
                maxWidth: CgWidths.list,
                top: widget.embedded ? (context.isCompact ? 12 : 24) : CgSpace.lg,
                children: [
                  if (widget.embedded) const CgPageHead(title: 'Profile', subtitle: 'Your account and security.'),
                  CgSplit(
                    breakAt: 820,
                    primaryFlex: 2,
                    secondaryFlex: 3,
                    primary: [
                      CgGlass(
                        padding: const EdgeInsets.fromLTRB(CgSpace.lg, CgSpace.xl, CgSpace.lg, CgSpace.lg),
                        child: Column(
                          children: [
                            CgAvatar(
                              name: profile.fullName,
                              photoUrl: profile.hasPhoto ? auth.api.myPhotoUrl : null,
                              headers: auth.photoHeaders,
                              size: 88,
                            ),
                            const SizedBox(height: CgSpace.md),
                            Text(profile.fullName, textAlign: TextAlign.center, style: CgText.h2),
                            const SizedBox(height: 2),
                            Text(profile.email, textAlign: TextAlign.center, style: CgText.small),
                            if (profile.phone != null) Text(profile.phone!, style: CgText.small),
                            const SizedBox(height: CgSpace.sm),
                            profile.faceRegistered
                                ? CgBadge.success('Face registered', icon: Icons.face_retouching_natural_rounded)
                                : CgBadge.warning('Face not registered', icon: Icons.warning_amber_rounded),
                          ],
                        ),
                      ),
                      const SizedBox(height: CgSpace.md),
                      CgCard(
                        title: 'Account details',
                        subtitle: 'Your photo and face photos are managed by the school office',
                        child: CgDefList([
                          CgDefList.text('Full name', profile.fullName),
                          CgDefList.text('Email', profile.email),
                          CgDefList.text('Contact number', profile.phone),
                          ('Profile photo', profile.hasPhoto ? CgBadge.success('Uploaded') : CgBadge.neutral('Not set')),
                        ]),
                      ),
                    ],
                    secondary: [
                      CgCard(
                        title: 'Pickup verification',
                        subtitle: 'Your face is checked at the school desk before a handover',
                        padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.sm, 0),
                        child: CgRow(
                          divider: false,
                          leading: CgIconTile(
                            icon: Icons.face_retouching_natural_rounded,
                            color: profile.faceRegistered ? CgColors.successText : CgColors.warning,
                            background: profile.faceRegistered ? CgColors.successSoft : CgColors.warningSoft,
                            size: 36,
                          ),
                          title: profile.faceRegistered ? 'Face registered' : 'Face not registered',
                          subtitle: profile.faceRegistered ? 'Managed by the school office' : 'Ask the school office to register your face',
                          trailing: profile.faceRegistered
                              ? CgBadge.success('Ready', icon: Icons.check_rounded)
                              : CgBadge.warning('Needed', icon: Icons.warning_amber_rounded),
                        ),
                      ),
                      CgCard(
                        title: 'My children',
                        subtitle: '${profile.students.length} linked',
                        padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.sm, 0),
                        child: profile.students.isEmpty
                            ? const Padding(
                                padding: EdgeInsets.symmetric(vertical: CgSpace.md),
                                child: Text('No children linked yet.', style: CgText.small),
                              )
                            : Column(children: [
                                for (final (i, s) in profile.students.indexed)
                                  CgRow(
                                    divider: i != profile.students.length - 1,
                                    leading: CgAvatar(
                                      name: s.fullName,
                                      photoUrl: s.hasPhoto ? auth.api.studentPhotoUrl(s.studentId) : null,
                                      headers: auth.photoHeaders,
                                      size: 36,
                                      square: true,
                                    ),
                                    title: s.fullName,
                                    subtitle: [s.grade ?? 'No grade', s.relationship ?? 'Guardian'].join(' · '),
                                    trailing: context.isCompact ? null : CgBadge.safety(s.safetyStatus),
                                    onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => StudentDetailScreen(student: s))),
                                  ),
                              ]),
                      ),
                      CgCard(
                        title: 'Security & notifications',
                        padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.sm, 0),
                        child: Column(children: [
                          CgRow(
                            leading: const CgIconTile(icon: Icons.lock_outline_rounded, color: CgColors.primaryDeep, background: CgColors.primarySoft, size: 36),
                            title: 'Change password',
                            onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const ChangePasswordScreen())),
                          ),
                          CgRow(
                            leading: const CgIconTile(icon: Icons.phonelink_lock_rounded, color: CgColors.primaryDeep, background: CgColors.primarySoft, size: 36),
                            title: 'Trusted phones',
                            subtitle: 'You enter the emailed code once on each phone. Tap to make every phone ask for it again.',
                            onTap: _forgetTrustedPhones,
                          ),
                          CgRow(
                            leading: const CgIconTile(icon: Icons.notifications_active_outlined, color: CgColors.infoText, background: CgColors.infoSoft, size: 36),
                            title: 'Alerts',
                            subtitle: 'Push notifications are registered when you sign in on this device',
                            divider: false,
                            onTap: () => Navigator.of(context).push(MaterialPageRoute(builder: (_) => const NotificationsScreen())),
                          ),
                        ]),
                      ),
                      Align(
                        alignment: context.isCompact ? Alignment.center : Alignment.centerLeft,
                        child: SizedBox(
                          width: context.isCompact ? double.infinity : null,
                          child: OutlinedButton.icon(
                            style: OutlinedButton.styleFrom(foregroundColor: CgColors.errorText, side: const BorderSide(color: CgColors.errorBorder)),
                            icon: const Icon(Icons.logout_rounded, size: 18),
                            label: const Text('Sign out'),
                            onPressed: () async {
                              await context.read<AuthProvider>().logout();
                              if (context.mounted) {
                                Navigator.of(context).pushAndRemoveUntil(MaterialPageRoute(builder: (_) => const LoginScreen()), (route) => false);
                              }
                            },
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
    );
  }
}
