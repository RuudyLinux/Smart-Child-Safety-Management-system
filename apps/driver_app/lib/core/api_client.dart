import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform, kIsWeb;
import 'package:http/http.dart' as http;

/// Base URL of ChildGuard.Api. Pass `--dart-define=API_BASE_URL=https://api.school.example` for a real device or a
/// deployed API. Without it the Android emulator uses its host alias and everything else uses localhost.
class ApiConfig {
  static const String _override = String.fromEnvironment('API_BASE_URL');

  static String get baseUrl {
    if (_override.isNotEmpty) return _override;
    if (kIsWeb) return 'http://localhost:5275';
    if (defaultTargetPlatform == TargetPlatform.android) return 'http://10.0.2.2:5275';
    return 'http://localhost:5275';
  }
}

class ApiException implements Exception {
  final String message;
  final int statusCode;

  /// True when the server could not be reached at all (no connection, timeout). Nothing was decided.
  bool get isOffline => statusCode == 0;

  ApiException(this.message, this.statusCode);

  @override
  String toString() => message;
}

/// JSON client for the driver endpoints. Holds the bearer token in memory; [SessionStore] persists it.
/// Every decision (card valid, guardian verified, checkpoint recorded) comes from the server's response.
class ApiClient {
  static const _timeout = Duration(seconds: 20);
  static const _uploadTimeout = Duration(seconds: 60);

  final http.Client _http;
  final String baseUrl;
  String? token;

  /// Called on any 401: the token is no longer valid (device revoked, sign-in disabled, expired).
  void Function()? onUnauthorized;

  ApiClient({http.Client? httpClient, String? baseUrl})
      : _http = httpClient ?? http.Client(),
        baseUrl = baseUrl ?? ApiConfig.baseUrl;

  Map<String, String> get _headers => {
        'Content-Type': 'application/json',
        'Accept': 'application/json',
        if (token != null) 'Authorization': 'Bearer $token',
      };

  /// Absolute URL for a path, for `Image.network`.
  String url(String path) => '$baseUrl$path';

  /// Just the bearer token, for image requests.
  Map<String, String> get authHeaders => {if (token != null) 'Authorization': 'Bearer $token'};

  Future<dynamic> get(String path) => _send(() => _http.get(Uri.parse('$baseUrl$path'), headers: _headers), _timeout);

  Future<dynamic> post(String path, [Object? body, bool upload = false]) => _send(
      () => _http.post(Uri.parse('$baseUrl$path'), headers: _headers, body: body == null ? null : jsonEncode(body)),
      upload ? _uploadTimeout : _timeout);

  Future<dynamic> _send(Future<http.Response> Function() call, Duration timeout) async {
    http.Response r;
    try {
      r = await call().timeout(timeout);
    } on TimeoutException {
      throw ApiException('The server did not answer in time. Check the connection and try again.', 0);
    } on http.ClientException {
      // Covers a lost connection on every platform (http wraps socket errors; a browser reports a failed fetch).
      throw ApiException('No connection to the school server.', 0);
    }

    final text = r.body;
    final decoded = text.isEmpty ? null : _tryDecode(text);
    if (r.statusCode >= 200 && r.statusCode < 300) return decoded;
    // Only a call made with a token can "lose" a session; a refused sign-in or activation is just an error.
    if (r.statusCode == 401 && token != null) {
      onUnauthorized?.call();
    }
    throw ApiException(_messageOf(decoded) ?? _fallback(r.statusCode), r.statusCode);
  }

  static dynamic _tryDecode(String text) {
    try {
      return jsonDecode(text);
    } catch (_) {
      return null;
    }
  }

  static String? _messageOf(dynamic body) {
    if (body is Map) {
      final m = body['message'] ?? body['title'];
      if (m is String && m.isNotEmpty) return m;
      final errors = body['errors'];
      if (errors is Map && errors.isNotEmpty) {
        final first = errors.values.first;
        if (first is List && first.isNotEmpty) return first.first.toString();
      }
    }
    return null;
  }

  static String _fallback(int status) => switch (status) {
        401 => 'Your session has ended. Sign in again.',
        403 => 'This account cannot do that.',
        404 => 'Not found.',
        429 => 'Too many requests. Wait a moment and try again.',
        _ => 'The server could not complete the request ($status).',
      };
}
