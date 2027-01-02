import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:planmi_staff/api/api_client.dart';
import 'package:planmi_staff/auth/device_store.dart';

class MemoryStore implements DeviceStore {
  MemoryStore({this.token, this.language});
  String? token;
  String? language;
  bool failWrites = false;

  /// Yazmayı bekletir; yarış durumları için.
  Completer<void>? writeGate;

  @override
  Future<String?> readRefreshToken() async => token;
  @override
  Future<void> writeRefreshToken(String value) async {
    await writeGate?.future;
    if (failWrites) throw Exception('yazılamadı');
    token = value;
  }

  @override
  Future<void> deleteRefreshToken() async => token = null;
  @override
  Future<String?> readLanguage() async => language;
  @override
  Future<void> writeLanguage(String code) async => language = code;
}

http.Response json(int status, Object? body) => http.Response(
  jsonEncode(body),
  status,
  headers: {'content-type': 'application/json; charset=utf-8'},
);

http.Response error(int status, String code) =>
    json(status, {'title': 'sunucu ayrıntısı', 'errorCode': code});

Map<String, Object?> userJson([String role = 'ClinicAdmin']) => {
  'id': '00000000-0000-0000-0000-000000000001',
  'email': 'personel@klinik.test',
  'fullName': 'Ayşe Yönetici',
  'role': role,
  'clinicId': role == 'SuperAdmin' ? null : 'c1',
  'clinicName': role == 'SuperAdmin' ? null : 'Papatya Diş Kliniği',
  'preferredLanguage': 'Tr',
};

Map<String, Object?> authJson(int n, {String role = 'ClinicAdmin'}) => {
  'accessToken': 'access-$n',
  'accessTokenExpiresAtUtc': '2027-01-02T10:15:00Z',
  'refreshToken': 'refresh-$n',
  'refreshTokenExpiresAtUtc': '2027-01-16T10:00:00Z',
  'user': userJson(role),
};

/// Sahte sunucu: her uç için yanıt verir, gelen istekleri kaydeder.
class FakeServer {
  FakeServer(this.handlers);
  final Map<String, FutureOr<http.Response> Function(http.Request)> handlers;
  final List<http.Request> requests = [];

  int count(String path) => requests.where((r) => r.url.path == path).length;
  Object? lastBody(String path) =>
      jsonDecode(requests.lastWhere((r) => r.url.path == path).body);

  ApiClient client(DeviceStore store) => ApiClient(
    baseUrl: Uri.parse('http://localhost:5081'),
    store: store,
    timeout: const Duration(seconds: 2),
    client: MockClient((r) async {
      requests.add(r);
      final handler = handlers[r.url.path];
      if (handler == null) return http.Response('', 404);
      return handler(r);
    }),
  );
}

const login = '/api/v1/auth/login';
const refresh = '/api/v1/auth/refresh';
const logout = '/api/v1/auth/logout';
const me = '/api/v1/auth/me';

Never offline(http.Request _) => throw http.ClientException('ağ yok');
