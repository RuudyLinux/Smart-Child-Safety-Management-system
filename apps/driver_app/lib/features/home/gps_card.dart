import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/theme.dart';
import '../../location/location_tracker.dart';
import '../../state/app_state.dart';
import '../../widgets/ui.dart';

/// Live GPS status on the dashboard. Always a word with the colour; tells the driver what to do when it is not live.
class GpsCard extends StatelessWidget {
  const GpsCard({super.key});

  @override
  Widget build(BuildContext context) {
    final t = context.watch<LocationTracker>();
    final app = context.read<AppState>();
    final (label, fg, bg, icon) = switch (t.status) {
      GpsStatus.live => ('Live', CgColors.success, CgColors.successSoft, Icons.gps_fixed),
      GpsStatus.acquiring => ('Finding position…', CgColors.info, CgColors.infoSoft, Icons.gps_not_fixed),
      GpsStatus.stale => ('No recent position', CgColors.warning, CgColors.warningSoft, Icons.gps_not_fixed),
      GpsStatus.uploadFailing => ('Not reaching the server', CgColors.warning, CgColors.warningSoft, Icons.cloud_off),
      GpsStatus.permissionNeeded => ('Location permission needed', CgColors.danger, CgColors.dangerSoft, Icons.location_disabled),
      GpsStatus.serviceDisabled => ('Location is switched off', CgColors.danger, CgColors.dangerSoft, Icons.location_off),
      GpsStatus.off => ('Off (no open trip)', CgColors.textMuted, CgColors.background, Icons.location_searching),
    };
    final f = t.lastFix;
    return Card(
      key: const Key('gps-card'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            Icon(icon, color: fg),
            const SizedBox(width: 8),
            Text('GPS', style: Theme.of(context).textTheme.titleMedium),
            const Spacer(),
            StatusChip(label, fg, bg),
          ]),
          if (f != null) ...[
            const SizedBox(height: 8),
            Text('Last fix ${formatTime(f.recordedAt)}${f.accuracy == null ? '' : ' · ± ${f.accuracy!.round()} m'}'
                '${f.speed == null ? '' : ' · ${(f.speed! * 3.6).round()} km/h'}',
                style: const TextStyle(color: CgColors.textMuted)),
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
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(t.lastError!, style: const TextStyle(color: CgColors.textMuted, fontSize: 12))),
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
