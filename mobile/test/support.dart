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

const userId = '00000000-0000-0000-0000-000000000001';

Map<String, Object?> userJson([String role = 'ClinicAdmin']) => {
  'id': userId,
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

const settings = '/api/v1/clinic/settings';
const dentists = '/api/v1/clinic/dentists';
const units = '/api/v1/clinic/units';
const appointments = '/api/v1/clinic/appointments';
const pending = '$appointments/pending';

/// Kurgusal randevu; [start] UTC ISO metnidir.
Map<String, Object?> appointmentJson(
  String id,
  String start, {
  String patient = 'Deniz Kurgu',
  String? phone = '0555 000 00 01',
  String dentist = 'd1',
  String status = 'Confirmed',
  int minutes = 30,
  bool emergency = false,
  bool outside = false,
  int? session,
}) => {
  'id': id,
  'patientId': 'p-$id',
  'patientName': patient,
  'patientPhone': phone,
  'dentistId': dentist,
  'unitId': 'u1',
  'treatmentTypeId': 't1',
  'treatmentName': {'tr': 'Kanal tedavisi', 'en': 'Root canal'},
  'startUtc': start,
  'endUtc': DateTime.parse(start)
      .add(Duration(minutes: minutes))
      .toIso8601String(),
  'status': status,
  'source': 'Online',
  'isEmergency': emergency,
  'isOutsideWorkingHours': outside,
  'version': 'v1',
  'seriesId': session == null ? null : 's1',
  'sessionNo': session,
  'sessionCount': session == null ? null : 3,
};

Map<String, Object?> detailJson(
  Map<String, Object?> appointment, {
  String? complaint = 'Soğuk içince sızlıyor',
  String? cancelReason,
  bool notes = true,
  String? email = 'deniz@ornek.test',
}) => {
  'appointment': appointment,
  'patientEmail': email,
  'patientLanguage': 'Tr',
  'complaintText': complaint,
  'cancelReason': cancelReason,
  'notes': [
    if (notes)
      {
        'id': 'n1',
        'authorUserId': 'x',
        'authorName': 'Elif Kaya',
        'body': 'Film çekildi',
        'createdAtUtc': '2027-01-03T21:30:00Z',
      },
  ],
  'history': <Object>[],
  'warnings': <Object>[],
};

/// Boş randevulu bir kliniğin uçları.
Map<String, FutureOr<http.Response> Function(http.Request)> clinicHandlers({
  String timeZone = 'Europe/Istanbul',
  String? linkedUser = userId,
}) => {
  settings: (_) => json(200, {'timeZoneId': timeZone, 'name': 'Papatya'}),
  dentists: (_) => json(200, [
    {
      'id': 'd1',
      'userId': linkedUser,
      'title': 'Dt.',
      'fullName': 'Elif Kaya',
      'isActive': true,
    },
    {
      'id': 'd2',
      'userId': null,
      'title': null,
      'fullName': 'Baran Yeni',
      'isActive': true,
    },
    {
      'id': 'd3',
      'userId': null,
      'title': 'Dt.',
      'fullName': 'Eski Hekim',
      'isActive': false,
    },
  ]),
  units: (_) => json(200, [
    {'id': 'u1', 'name': 'Ünite 1', 'isActive': true},
  ]),
  appointments: (_) => json(200, <Object>[]),
  pending: (_) => json(200, {'total': 0, 'items': <Object>[]}),
};
