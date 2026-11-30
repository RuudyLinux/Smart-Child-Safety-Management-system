import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/theme.dart';
import '../../location/location_tracker.dart';
import '../../state/app_state.dart';
import '../../widgets/cg.dart';
import '../../widgets/ui.dart';

/// Live GPS status on the dashboard. Always a word with the colour; tells the driver what to do when it is not live.
class GpsCard extends StatelessWidget {
  const GpsCard({super.key});

  @override
  Widget build(BuildContext context) {
    final t = context.watch<LocationTracker>();
    final app = context.read<AppState>();
    final (label, fg, bg, icon) = switch (t.status) {
      GpsStatus.live => ('Live', CgColors.successText, CgColors.successSoft, Icons.gps_fixed),
      GpsStatus.acquiring => ('Finding position…', CgColors.infoText, CgColors.infoSoft, Icons.gps_not_fixed),
      GpsStatus.stale => ('No recent position', CgColors.warning, CgColors.warningSoft, Icons.gps_not_fixed),
      GpsStatus.uploadFailing => ('Not reaching the server', CgColors.warning, CgColors.warningSoft, Icons.cloud_off),
      GpsStatus.permissionNeeded => ('Location permission needed', CgColors.errorText, CgColors.errorSoft, Icons.location_disabled),
      GpsStatus.serviceDisabled => ('Location is switched off', CgColors.errorText, CgColors.errorSoft, Icons.location_off),
      GpsStatus.off => ('Off (no open trip)', CgColors.textMuted, CgColors.surface2, Icons.location_searching),
    };
    final f = t.lastFix;
    return Padding(
      padding: const EdgeInsets.only(bottom: CgSpace.md),
      child: CgGlass(
        key: const Key('gps-card'),
        padding: const EdgeInsets.all(CgSpace.md),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            CgIconTile(icon: icon, color: fg, background: bg, size: 36),
            const SizedBox(width: CgSpace.sm),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                const Text('Bus location', style: CgText.h3),
                const SizedBox(height: 4),
                StatusChip(label, fg, bg),
              ]),
            ),
          ]),
          if (f != null) ...[
            const SizedBox(height: 8),
            Text('Last fix ${formatTime(f.recordedAt)}${f.accuracy == null ? '' : ' · ± ${f.accuracy!.round()} m'}'
                '${f.speed == null ? '' : ' · ${(f.speed! * 3.6).round()} km/h'}',
                style: CgText.small),
          ],
          if (t.waiting > 0 && t.status != GpsStatus.live)
            Text('${t.waiting} position${t.waiting == 1 ? '' : 's'} waiting to be sent', style: const TextStyle(color: CgColors.warning)),
          if (t.running && !t.backgroundAllowed)
            const Padding(
              padding: EdgeInsets.only(top: 8),
              child: Text(kIsWeb
                  ? 'In a browser the bus position is sent only while this page is open and the screen is on. Use the Android app for trips.'
                  : 'Location is allowed only while the app is open. Choose "Allow all the time" so tracking continues with the screen off.',
                  style: TextStyle(color: CgColors.warning)),
            ),
          if (t.lastError != null && t.status != GpsStatus.live)
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(t.lastError!, style: CgText.caption)),
          if (t.status == GpsStatus.permissionNeeded || t.status == GpsStatus.serviceDisabled || (!kIsWeb && t.running && !t.backgroundAllowed)) ...[
            const SizedBox(height: 8),
            Row(children: [
              if (!kIsWeb) ...[
                Expanded(child: OutlinedButton(onPressed: t.source.openSettings, child: const Text('Open settings'))),
                const SizedBox(width: 8),
              ],
              Expanded(child: FilledButton(onPressed: app.retryLocation, child: const Text('Try again'))),
            ]),
          ],
        ]),
      ),
    );
  }
}
