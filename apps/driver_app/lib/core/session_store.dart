import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// What the phone keeps between launches. The device secret is the phone's half of the device binding: it is
/// returned once at activation, never shown, and kept in the platform keystore (Keychain / Android Keystore).
class StoredSession {
  final String? employeeCode;
  final String? deviceSecret;
  final String? token;
  final DateTime? tokenExpiresAt;
  final String? driverName;

  const StoredSession({this.employeeCode, this.deviceSecret, this.token, this.tokenExpiresAt, this.driverName});

  bool get isActivated => employeeCode != null && deviceSecret != null;
  bool tokenValidAt(DateTime now) => token != null && tokenExpiresAt != null && tokenExpiresAt!.isAfter(now);
}

abstract class SessionStore {
  Future<StoredSession> read();
  Future<void> saveActivation({required String employeeCode, required String deviceSecret});
  Future<void> saveToken(String token, DateTime expiresAt, String driverName);
  Future<void> clearToken();
  /// Forgets the activation too (the phone must be activated again with a new code).
  Future<void> clearAll();
}

class SecureSessionStore implements SessionStore {
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(),
    iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock_this_device),
  );
  static const _kCode = 'cg_driver_employee_code';
  static const _kSecret = 'cg_driver_device_secret';
  static const _kToken = 'cg_driver_token';
  static const _kExpires = 'cg_driver_token_expires';
  static const _kName = 'cg_driver_name';

  @override
  Future<StoredSession> read() async {
    final all = await _storage.readAll();
    return StoredSession(
      employeeCode: all[_kCode],
      deviceSecret: all[_kSecret],
      token: all[_kToken],
      tokenExpiresAt: DateTime.tryParse(all[_kExpires] ?? ''),
      driverName: all[_kName],
    );
  }

  @override
  Future<void> saveActivation({required String employeeCode, required String deviceSecret}) async {
    await _storage.write(key: _kCode, value: employeeCode);
    await _storage.write(key: _kSecret, value: deviceSecret);
  }

  @override
  Future<void> saveToken(String token, DateTime expiresAt, String driverName) async {
    await _storage.write(key: _kToken, value: token);
    await _storage.write(key: _kExpires, value: expiresAt.toUtc().toIso8601String());
    await _storage.write(key: _kName, value: driverName);
  }

  @override
  Future<void> clearToken() async {
    await _storage.delete(key: _kToken);
    await _storage.delete(key: _kExpires);
  }

  @override
  Future<void> clearAll() => _storage.deleteAll();
}
