import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:planmi_staff/api/api_client.dart';
import 'package:planmi_staff/api/api_error.dart';
import 'package:planmi_staff/auth/auth_models.dart';

import 'support.dart';

Matcher apiError(int status, String code) => isA<ApiError>()
    .having((e) => e.status, 'status', status)
    .having((e) => e.code, 'code', code);

void main() {
  late MemoryStore store;
  late FakeServer server;
  late ApiClient api;
  late int expired;

  /// 1. oturumla başlar; /me yalnızca yenilenmiş token'ı kabul eder.
  Future<void> setUpSession({
    FutureOr<http.Response> Function(http.Request)? onRefresh,
  }) async {
    store = MemoryStore();
    expired = 0;
    server = FakeServer({
      me: (r) => r.headers['Authorization'] == 'Bearer access-1'
          ? http.Response('', 401)
          : json(200, userJson()),
      refresh: onRefresh ?? (_) => json(200, authJson(2)),
      logout: (_) => http.Response('', 204),
    });
    api = server.client(store)..onSessionExpired = () => expired++;
    await api.startSession(AuthResult.fromJson(authJson(1)));
  }

  test('aynı anda gelen 401 yanıtları tek yenileme yapar, istekler bir kez tekrarlanır', () async {
    await setUpSession();
    final results = await Future.wait([
      for (var i = 0; i < 5; i++) api.request('GET', me),
    ]);
    expect(results, hasLength(5));
    expect(server.count(refresh), 1);
    expect(server.lastBody(refresh), {'refreshToken': 'refresh-1'});
    expect(server.count(me), 10);
    expect(store.token, 'refresh-2');
  });

  test('yeni token telefona yazılmadan kullanılmaz', () async {
    await setUpSession();
    store.writeGate = Completer();
    final pending = api.request('GET', me);
    await pumpEventQueue();
    expect(server.count(refresh), 1);
    expect(server.count(me), 1, reason: 'yazma bitmeden tekrar yok');
    store.writeGate!.complete();
    await pending;
    expect(server.count(me), 2);
  });

  for (final (status, code) in [
    (400, 'validation.invalid'),
    (401, 'auth.invalidRefreshToken'),
    (403, 'auth.userInactive'),
  ]) {
    test('yenileme $status ile reddedilirse oturum silinir', () async {
      await setUpSession(onRefresh: (_) => error(status, code));
      await expectLater(api.request('GET', me), throwsA(isA<ApiError>()));
      expect(store.token, isNull);
      expect(expired, 1);
    });
  }

  for (final (name, handler, code)
      in <(String, FutureOr<http.Response> Function(http.Request), String)>[
        ('bağlantı yok', offline, 'common.network'),
        (
          '429',
          (_) => error(429, 'common.tooManyRequests'),
          'common.tooManyRequests',
        ),
        ('500', (_) => error(500, 'common.unexpected'), 'common.unexpected'),
        (
          'otel Wi-Fi sayfası',
          (_) => http.Response('<html>', 200),
          'common.unexpected',
        ),
        (
          'ara sunucunun 403 sayfası',
          (_) => http.Response('<html>', 403),
          'common.unexpected',
        ),
        (
          'ara sunucunun 401 sayfası',
          (_) => http.Response('<html>', 401),
          'auth.unauthorized',
        ),
      ]) {
    test('yenilemede $name oturumu kapatmaz', () async {
      await setUpSession(onRefresh: handler);
      await expectLater(
        api.request('GET', me),
        throwsA(isA<ApiError>().having((e) => e.code, 'code', code)),
      );
      expect(store.token, 'refresh-1');
      expect(expired, 0);
    });
  }

  test('çıkıştan sonra dönen yenileme yanıtı yok sayılır', () async {
    final gate = Completer<http.Response>();
    await setUpSession(onRefresh: (_) => gate.future);
    final pending = expectLater(
      api.request('GET', me),
      throwsA(isA<ApiError>()),
    );
    await pumpEventQueue();
    expect(await api.endSession(), 'refresh-1');
    gate.complete(json(200, authJson(2)));
    await pending;
    expect(store.token, isNull);
    expect(expired, 0);
  });

  test('geç biten yazma, çıkışta silinen token\'ı geri getirmez', () async {
    await setUpSession();
    store.writeGate = Completer();
    final pending = expectLater(
      api.request('GET', me),
      throwsA(isA<ApiError>()),
    );
    await pumpEventQueue();
    final ended = api.endSession();
    store.writeGate!.complete();
    await ended;
    await pending;
    expect(store.token, isNull);
  });

  test('önceki oturumun geç reddi yeni oturumu kapatmaz', () async {
    final gate = Completer<http.Response>();
    await setUpSession(onRefresh: (_) => gate.future);
    final pending = expectLater(
      api.request('GET', me),
      throwsA(isA<ApiError>()),
    );
    await pumpEventQueue();
    await api.endSession();
    await api.startSession(AuthResult.fromJson(authJson(3)));
    gate.complete(error(401, 'auth.invalidRefreshToken'));
    await pending;
    expect(store.token, 'refresh-3');
    expect(expired, 0);
  });

  test(
    'token yazılamazsa eskisi telefonda kalmaz, oturum bellekte sürer',
    () async {
      await setUpSession();
      store.failWrites = true;
      await api.request('GET', me);
      expect(store.token, isNull);
      await api.request('GET', me);
      expect(server.count(refresh), 1);
    },
  );

  test('yazma isteği bağlantı hatasında kendiliğinden tekrarlanmaz', () async {
    await setUpSession();
    server.handlers['/api/v1/clinic/x'] = offline;
    await expectLater(
      api.request('POST', '/api/v1/clinic/x', {'a': 1}),
      throwsA(apiError(0, 'common.network')),
    );
    expect(server.count('/api/v1/clinic/x'), 1);
  });

  test('yanıt zaman aşımına uğrarsa bağlantı hatasıdır', () async {
    final slow = ApiClient(
      baseUrl: Uri.parse('http://localhost:5081'),
      store: MemoryStore(),
      timeout: const Duration(milliseconds: 20),
      client: _NeverClient(),
    );
    await expectLater(
      slow.login('a@b.test', 'x'),
      throwsA(apiError(0, 'common.network')),
    );
  });

  test('hata kodu ve durum sunucudan okunur', () async {
    await setUpSession();
    server.handlers[login] = (_) => error(401, 'auth.invalidCredentials');
    await expectLater(
      api.login('a@b.test', 'x'),
      throwsA(apiError(401, 'auth.invalidCredentials')),
    );
    server.handlers[login] = (_) => json(200, {'beklenmeyen': true});
    await expectLater(
      api.login('a@b.test', 'x'),
      throwsA(apiError(0, 'common.unexpected')),
    );
  });
}

class _NeverClient extends http.BaseClient {
  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) =>
      Completer<http.StreamedResponse>().future;
}
