import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

import '../auth/auth_models.dart';
import '../auth/device_store.dart';
import 'api_error.dart';

/// Oturum yenilemenin sonucu: başarılı, sunucu reddetti (oturum bitti) veya sunucuya ulaşılamadı (oturum korunur).
sealed class RefreshOutcome {
  const RefreshOutcome();
}

class Refreshed extends RefreshOutcome {
  const Refreshed(this.auth);
  final AuthResult auth;
}

class RefreshRejected extends RefreshOutcome {
  const RefreshRejected();
}

class RefreshUnavailable extends RefreshOutcome {
  const RefreshUnavailable(this.error);
  final ApiError error;
}

/// PlanMi API istemcisi; web'deki `api/client.ts` ile aynı oturum kuralları.
///
/// - Erişim token'ı yalnızca bellektedir, refresh token [DeviceStore]'dadır.
/// - Aynı anda gelen 401'ler tek yenilemeyi bekler. Yeni token önce telefona yazılır, sonra kullanılır: uygulama arada kapanırsa eski
///   token'la açılıp çalınma sayılmaz.
/// - Oturum değişince [_generation] artar; önceki oturumdan geç dönen yanıt yeni oturuma dokunamaz.
class ApiClient {
  ApiClient({
    required this.baseUrl,
    required this.store,
    http.Client? client,
    this.timeout = const Duration(seconds: 15),
  }) : _http = client ?? http.Client();

  /// Gövdesiz 401: korumalı uçta "erişim token'ı geçersiz" demektir. Yenileme ucu ise reddederken her zaman kendi kodunu yazar.
  static const _noCode = 'auth.unauthorized';

  final Uri baseUrl;
  final DeviceStore store;
  final Duration timeout;
  final http.Client _http;

  /// Sunucu oturumu reddettiğinde bir kez çağrılır.
  void Function()? onSessionExpired;

  String? _accessToken;
  String? _refreshToken;
  int _generation = 0;
  Future<RefreshOutcome>? _refreshing;
  Future<void> _lastWrite = Future.value();

  Future<void> startSession(AuthResult auth) async {
    _generation++;
    _refreshing = null;
    await _save(auth);
  }

  /// Telefondaki ve bellekteki oturumu siler; sunucuda kapatılabilmesi için refresh token'ı döner.
  Future<String?> endSession() async {
    _generation++;
    _refreshing = null;
    final token = _refreshToken;
    _accessToken = null;
    _refreshToken = null;
    await _inOrder(store.deleteRefreshToken);
    return token;
  }

  /// Telefonda kayıtlı oturum varsa yeniler; yoksa null.
  Future<RefreshOutcome?> restoreSession() async {
    _refreshToken ??= await store.readRefreshToken();
    return _refreshToken == null ? null : refresh();
  }

  Future<AuthResult> login(String email, String password) async => _parseAuth(
    await _send('POST', '/api/v1/auth/login', {
      'email': email,
      'password': password,
    }),
  );

  /// Oturumu sunucuda kapatır. Bağlantı yoksa false: token telefondan zaten silinmiştir, sunucudaki kayıt süresi dolunca biter.
  Future<bool> revoke(String refreshToken) async {
    try {
      await _send('POST', '/api/v1/auth/logout', {
        'refreshToken': refreshToken,
      });
      return true;
    } on ApiError {
      return false;
    }
  }

  /// Oturumlu istek. Yalnızca 401'de (istek işlenmemiştir) bir kez tekrarlanır; kaybolan yanıt kendiliğinden tekrarlanmaz.
  Future<Object?> request(String method, String path, [Object? body]) async {
    final startedIn = _generation;
    try {
      return await _send(method, path, body, _accessToken);
    } on ApiError catch (e) {
      if (e.status != 401 || startedIn != _generation) rethrow;
      final outcome = await refresh();
      if (startedIn != _generation) rethrow;
      switch (outcome) {
        case Refreshed():
          return _send(method, path, body, _accessToken);
        case RefreshRejected():
          rethrow;
        case RefreshUnavailable(:final error):
          throw error;
      }
    }
  }

  Future<RefreshOutcome> refresh() {
    final running = _refreshing;
    if (running != null) return running;
    late final Future<RefreshOutcome> current;
    current = _refresh().whenComplete(() {
      if (identical(_refreshing, current)) _refreshing = null;
    });
    return _refreshing = current;
  }

  Future<RefreshOutcome> _refresh() async {
    final startedIn = _generation;
    final token = _refreshToken;
    if (token == null) return const RefreshRejected();
    try {
      final auth = _parseAuth(
        await _send('POST', '/api/v1/auth/refresh', {'refreshToken': token}),
      );
      if (startedIn != _generation) return const RefreshRejected();
      await _save(auth);
      return Refreshed(auth);
    } on ApiError catch (e) {
      // 429, sunucu hatası veya bağlantı kopması oturumu kapatmaz.
      if (!const [400, 401, 403].contains(e.status) || e.code == _noCode) {
        return RefreshUnavailable(e);
      }
      if (startedIn == _generation) {
        await endSession();
        onSessionExpired?.call();
      }
      return const RefreshRejected();
    }
  }

  Future<void> _save(AuthResult auth) async {
    final savingIn = _generation;
    final written = await _inOrder(
      () => store.writeRefreshToken(auth.refreshToken),
    );
    // Yazılamazsa oturum yalnızca bellekte sürer; telefonda kalan eski token sonradan çalınma sayılmasın diye silinir.
    if (!written && savingIn == _generation) {
      await _inOrder(store.deleteRefreshToken);
    }
    if (savingIn != _generation) return;
    _refreshToken = auth.refreshToken;
    _accessToken = auth.accessToken;
  }

  /// Telefona yazma ve silme çağrıldığı sırayla yapılır: geç biten bir yazma, çıkışta silinen token'ı geri getiremez.
  Future<bool> _inOrder(Future<void> Function() action) {
    final result = _lastWrite.then((_) async {
      try {
        await action();
        return true;
      } on Exception {
        return false;
      }
    });
    _lastWrite = result;
    return result;
  }

  AuthResult _parseAuth(Object? json) {
    try {
      return AuthResult.fromJson(json as Map<String, dynamic>);
    } on TypeError {
      throw ApiError.unexpected;
    }
  }

  Future<Object?> _send(
    String method,
    String path, [
    Object? body,
    String? accessToken,
  ]) async {
    final request = http.Request(method, baseUrl.resolve(path))
      ..followRedirects = false
      ..headers['Accept'] = 'application/json';
    if (accessToken != null) {
      request.headers['Authorization'] = 'Bearer $accessToken';
    }
    if (body != null) {
      request.headers['Content-Type'] = 'application/json';
      request.body = jsonEncode(body);
    }
    final http.Response response;
    try {
      response = await Future(
        () async => http.Response.fromStream(await _http.send(request)),
      ).timeout(timeout);
    } on Exception {
      // Ayrıntı (adres, ağ adı) ne ekrana ne loga yazılır.
      throw ApiError.network;
    }
    final Object? json;
    try {
      final text = utf8.decode(response.bodyBytes);
      json = text.isEmpty ? null : jsonDecode(text);
    } on FormatException {
      throw _withoutCode(response.statusCode);
    }
    if (response.statusCode >= 200 && response.statusCode < 300) return json;
    if (json case {'errorCode': final String code}) {
      throw ApiError(response.statusCode, code);
    }
    throw _withoutCode(response.statusCode);
  }

  /// Yanıtta `errorCode` yoksa araya giren bir ağ sayfası olabilir (ör. otel Wi-Fi'ı): durum kodu oturumu kapatacak biçimde yorumlanmaz.
  ApiError _withoutCode(int status) => switch (status) {
    429 => const ApiError(429, 'common.tooManyRequests'),
    401 => const ApiError(401, _noCode),
    >= 500 => ApiError(status, 'common.unexpected'),
    _ => ApiError.unexpected,
  };
}
