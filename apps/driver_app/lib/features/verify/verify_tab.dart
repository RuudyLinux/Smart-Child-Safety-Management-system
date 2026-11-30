import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/layout.dart';
import '../../core/theme.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../shell/driver_shell.dart';
import 'verify_screen.dart';

/// The Verify section of the menu. Scanning needs a running trip, so without one it explains why and leads back to
/// Home, where trips are started and resumed.
class VerifyTab extends StatelessWidget {
  const VerifyTab({super.key});

  @override
  Widget build(BuildContext context) {
    final app = context.watch<AppState>();
    final bus = app.bus;
    final trip = app.trip;
    if (bus != null && trip != null && trip.state == TripState.active) {
      // A new trip starts a fresh verification.
      return VerifyScreen(key: ValueKey(trip.tripId), trip: trip, bus: bus, embedded: true);
    }
    final (title, message) = bus == null
        ? ('No bus assigned', 'Ask the school office to assign you as a bus driver.')
        : trip == null
        ? ('No trip running', 'Start the morning or afternoon trip on Home, then scan students here.')
        : ('Trip paused', 'Resume the trip on Home. Student scans are refused while it is paused.');
    return CgPageBody(
      children: [
        const SizedBox(height: CgSpace.xl),
        CgGlass(
          padding: const EdgeInsets.all(CgSpace.xl),
          child: Column(
            children: [
              const CgIconTile(icon: Icons.contactless_outlined, color: CgColors.primaryDeep, background: CgColors.primarySoft, size: 56),
              const SizedBox(height: CgSpace.md),
              Text(title, key: const Key('verify-unavailable'), style: CgText.h2, textAlign: TextAlign.center),
              const SizedBox(height: CgSpace.xs),
              Text(message, style: CgText.body, textAlign: TextAlign.center),
              if (bus != null) ...[
                const SizedBox(height: CgSpace.lg),
                FilledButton.icon(
                  onPressed: () => context.read<ShellController>().go(DriverTab.home),
                  icon: const Icon(Icons.space_dashboard_outlined),
                  label: const Text('Go to Home'),
                ),
              ],
            ],
          ),
        ),
      ],
    );
  }
}
