import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:planmi_staff/api/base_url.dart';
import 'package:planmi_staff/auth/auth_models.dart';
import 'package:planmi_staff/auth/device_store.dart';
import 'package:planmi_staff/auth/session.dart';

import 'support.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  FakeServer serverFor(String role) => FakeServer({
    login: (_) => json(200, authJson(1, role: role)),
    refresh: (_) => json(200, authJson(2, role: role)),
    logout: (_) => http.Response('', 204),
  });

  for (final role in ['ClinicAdmin', 'Dentist', 'Receptionist']) {
    test(
      '$role girer; çıkışta token telefondan silinir ve sunucuda kapanır',
      () async {
        final store = MemoryStore();
        final server = serverFor(role);
        final session = Session(server.client(store));
        await session.restore();
        expect(session.state, isA<SignedOut>());
        await session.login('a@b.test', 'x');
        expect((session.state as SignedIn).user.role.apiName, role);
        expect(store.token, 'refresh-1');
        await session.logout();
        expect((session.state as SignedOut).notice, SignedOutNotice.none);
        expect(store.token, isNull);
        expect(server.lastBody(logout), {'refreshToken': 'refresh-1'});
      },
    );
  }

  for (final role in ['SuperAdmin', 'YeniRol']) {
    test('$role: token telefona yazılmaz ve hemen iptal edilir', () async {
      final store = _CountingStore();
      final server = serverFor(role);
      final session = Session(server.client(store));
      await session.login('a@b.test', 'x');
      expect(
        (session.state as SignedOut).notice,
        SignedOutNotice.unsupportedRole,
      );
      expect(store.writes, 0);
      expect(server.lastBody(logout), {'refreshToken': 'refresh-1'});
    });
  }

  test('kayıtlı oturumla açılır', () async {
    final store = MemoryStore(token: 'refresh-1');
    final session = Session(serverFor('Dentist').client(store));
    await session.restore();
    expect(session.state, isA<SignedIn>());
    expect(store.token, 'refresh-2');
  });

  test('açılışta bağlantı yoksa oturum silinmez, sonra devam eder', () async {
    final store = MemoryStore(token: 'refresh-1');
    final server = serverFor('Dentist')..handlers[refresh] = offline;
    final session = Session(server.client(store));
    await session.restore();
    expect((session.state as RestoreFailed).error.isOffline, isTrue);
    expect(store.token, 'refresh-1');
    server.handlers[refresh] = (_) => json(200, authJson(2));
    await session.restore();
    expect(session.state, isA<SignedIn>());
  });

  test('açılışta sunucu reddederse yeniden giriş istenir', () async {
    final store = MemoryStore(token: 'refresh-1');
    final server = serverFor('Dentist')
      ..handlers[refresh] = (_) => error(401, 'auth.invalidRefreshToken');
    final session = Session(server.client(store));
    await session.restore();
    expect((session.state as SignedOut).notice, SignedOutNotice.expired);
    expect(store.token, isNull);
  });

  test(
    'bağlantısız çıkış telefonda tamamlanır ve kullanıcıya söylenir',
    () async {
      final store = MemoryStore();
      final server = serverFor('Dentist')..handlers[logout] = offline;
      final session = Session(server.client(store));
      await session.login('a@b.test', 'x');
      await session.logout();
      expect(store.token, isNull);
      expect((session.state as SignedOut).notice, SignedOutNotice.notRevoked);
    },
  );

  group('güvenli saklama', () {
    test('telefona yalnızca refresh token ve dil yazılır', () async {
      FlutterSecureStorage.setMockInitialValues({});
      const store = SecureDeviceStore();
      final session = Session(serverFor('Dentist').client(store));
      await session.login('a@b.test', 'x');
      await store.writeLanguage('en');
      const raw = FlutterSecureStorage();
      expect(await raw.readAll(), {
        'refreshToken': 'refresh-1',
        'language': 'en',
      });
      await session.logout();
      expect(await raw.readAll(), {'language': 'en'});
    });

    test('depo okunamazsa oturum yokmuş gibi davranılır', () async {
      const store = SecureDeviceStore(_BrokenStorage());
      expect(await store.readRefreshToken(), isNull);
    });
  });

  test('bilinmeyen rol çökme değildir', () {
    expect(StaffRole.parse('YeniRol'), StaffRole.unknown);
    expect(StaffRole.parse(null), StaffRole.unknown);
    expect(StaffRole.parse(''), StaffRole.unknown);
  });

  test('yayın derlemesi yalnızca https kabul eder', () {
    expect(
      parseBaseUrl('https://api.ornek.test/', release: true).toString(),
      'https://api.ornek.test',
    );
    expect(parseBaseUrl('http://localhost:5081', release: false).port, 5081);
    for (final (url, release) in [
      ('http://localhost:5081', true),
      ('http://api.ornek.test', true),
      ('http://192.168.1.5:5080', false),
      ('http://localhost.ornek.test', false),
      ('https://a:b@api.ornek.test', true),
      ('', false),
    ]) {
      expect(
        () => parseBaseUrl(url, release: release),
        throwsArgumentError,
        reason: '$url release=$release',
      );
    }
  });
}

class _CountingStore extends MemoryStore {
  int writes = 0;
  @override
  Future<void> writeRefreshToken(String value) {
    writes++;
    return super.writeRefreshToken(value);
  }
}

class _BrokenStorage implements FlutterSecureStorage {
  const _BrokenStorage();
  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw PlatformException(code: 'keystore');
}
