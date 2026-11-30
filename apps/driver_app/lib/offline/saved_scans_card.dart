import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../core/theme.dart';
import '../widgets/cg.dart';
import '../widgets/ui.dart';
import 'scan_queue.dart';

/// Home: scans taken without a connection, with their state (Pending sync, Synced, Failed). Hidden when empty.
class SavedScansCard extends StatelessWidget {
  const SavedScansCard({super.key});

  @override
  Widget build(BuildContext context) {
    final q = context.watch<ScanQueue?>()!;
    if (q.isEmpty) return const SizedBox.shrink();
    final pending = q.pending.length;
    return CgCard(
      key: const Key('saved-scans'),
      title: 'Saved scans',
      subtitle: '${q.pending.length} pending sync · ${q.synced.length} synced · ${q.failed.length} failed',
      trailing: pending == 0
          ? null
          : TextButton.icon(
              key: const Key('send-saved-scans'),
              onPressed: q.syncing ? null : q.syncNow,
              icon: q.syncing
                  ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.cloud_upload_outlined, size: 18),
              label: const Text('Send now'),
            ),
      padding: const EdgeInsets.fromLTRB(CgSpace.md, 0, CgSpace.sm, 0),
      child: Column(children: [
        for (final (i, s) in [...q.failed, ...q.pending, ...q.synced.reversed].indexed)
          CgRow(
            divider: i != q.scans.length - 1,
            leading: CgIconTile(
              icon: switch (s.status) {
                QueuedScanStatus.pending => Icons.schedule_rounded,
                QueuedScanStatus.synced => Icons.check_circle_outline_rounded,
                QueuedScanStatus.failed => Icons.error_outline_rounded,
              },
              color: switch (s.status) {
                QueuedScanStatus.pending => CgColors.warning,
                QueuedScanStatus.synced => CgColors.successText,
                QueuedScanStatus.failed => CgColors.errorText,
              },
              background: switch (s.status) {
                QueuedScanStatus.pending => CgColors.warningSoft,
                QueuedScanStatus.synced => CgColors.successSoft,
                QueuedScanStatus.failed => CgColors.errorSoft,
              },
              size: 36,
            ),
            title: s.studentName ?? 'Card ${s.maskedUid}',
            subtitle: [
              '${s.stopName} · tapped ${formatTime(s.recordedAt)}',
              switch (s.status) {
                QueuedScanStatus.pending => 'Pending sync',
                QueuedScanStatus.synced => 'Synced${s.message == null ? '' : ' · ${s.message}'}',
                QueuedScanStatus.failed => 'Failed: ${s.message ?? 'refused'}',
              },
            ].join('\n'),
            trailing: s.status == QueuedScanStatus.failed
                ? IconButton(tooltip: 'Dismiss', onPressed: () => q.dismiss(s.scanId), icon: const Icon(Icons.close_rounded, size: 18))
                : null,
          ),
      ]),
    );
  }
}
