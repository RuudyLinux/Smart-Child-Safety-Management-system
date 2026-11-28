/// Emergency / SOS kinds, with the API names.
enum EmergencyKind {
  medical('Medical', 'Medical emergency'),
  accident('Accident', 'Accident'),
  breakdown('VehicleBreakdown', 'Vehicle breakdown'),
  studentSafety('StudentSafety', 'Student safety issue'),
  security('Security', 'Security incident'),
  other('Other', 'Other emergency');

  const EmergencyKind(this.apiName, this.label);
  final String apiName;
  final String label;
}

/// The server's record of a report. Only a report returned by the server counts as sent.
class EmergencyReport {
  final int emergencyId;
  final String type;
  final String status; // Open | Acknowledged | Resolved
  final String busNumber;
  final DateTime? receivedAt;
  final DateTime? acknowledgedAt;
  final String? resolution;
  final int adminEmailsSent;
  final int adminEmailsFailed;
  final int guardiansNotified;

  EmergencyReport(this.emergencyId, this.type, this.status, this.busNumber, this.receivedAt, this.acknowledgedAt, this.resolution,
      this.adminEmailsSent, this.adminEmailsFailed, this.guardiansNotified);

  factory EmergencyReport.fromJson(Map<String, dynamic> j) => EmergencyReport(
        (j['emergencyId'] as num).toInt(),
        j['type']?.toString() ?? '',
        j['status']?.toString() ?? 'Open',
        j['busNumber']?.toString() ?? '',
        DateTime.tryParse(j['receivedAt']?.toString() ?? '')?.toLocal(),
        DateTime.tryParse(j['acknowledgedAt']?.toString() ?? '')?.toLocal(),
        j['resolution']?.toString(),
        (j['adminEmailsSent'] as num?)?.toInt() ?? 0,
        (j['adminEmailsFailed'] as num?)?.toInt() ?? 0,
        (j['guardiansNotified'] as num?)?.toInt() ?? 0,
      );
}
