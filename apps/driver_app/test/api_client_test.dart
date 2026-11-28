import 'package:driver_app/core/api_client.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  http.Client answering(int status, String body) => MockClient((_) async => http.Response(body, status, headers: {'content-type': 'application/json'}));

  test('a refused sign-in (no token yet) is an error, not a sign-out', () async {
    var signedOut = false;
    final c = ApiClient(httpClient: answering(401, '{"message":"That activation code is not valid."}'), baseUrl: 'http://x')
      ..onUnauthorized = () => signedOut = true;
    await expectLater(c.post('/api/driver/auth/activate', {}), throwsA(isA<ApiException>().having((e) => e.message, 'message', contains('activation code'))));
    expect(signedOut, isFalse);
  });

  test('a 401 on an authenticated call signs the driver out', () async {
    var signedOut = false;
    final c = ApiClient(httpClient: answering(401, ''), baseUrl: 'http://x')
      ..token = 't'
      ..onUnauthorized = () => signedOut = true;
    await expectLater(c.get('/api/driver/me'), throwsA(isA<ApiException>()));
    expect(signedOut, isTrue);
  });

  test('server message is passed through; no connection is reported as offline', () async {
    final c = ApiClient(httpClient: answering(400, '{"message":"Today is not a school day."}'), baseUrl: 'http://x');
    await expectLater(c.post('/api/driver/trips', {}), throwsA(isA<ApiException>().having((e) => e.message, 'm', 'Today is not a school day.')));
    final off = ApiClient(httpClient: MockClient((_) async => throw http.ClientException('down')), baseUrl: 'http://x');
    await expectLater(off.get('/api/driver/me'), throwsA(isA<ApiException>().having((e) => e.isOffline, 'offline', isTrue)));
  });
}
