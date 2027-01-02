import 'package:flutter/foundation.dart';

import '../api/api_client.dart';
import '../api/api_error.dart';
import 'auth_models.dart';

sealed class SessionState {
  const SessionState();
}

/// Uygulama açıldı, telefondaki oturum deneniyor.
class Restoring extends SessionState {
  const Restoring();
}

/// Telefonda oturum var ama sunucuya ulaşılamadı; oturum silinmez, yeniden denenir.
class RestoreFailed extends SessionState {
  const RestoreFailed(this.error);
  final ApiError error;
}

enum SignedOutNotice {
  none,
  expired,

  /// Süper admin (veya bu sürümün tanımadığı rol) mobil uygulamayı kullanamaz.
  unsupportedRole,

  /// Çıkış telefonda yapıldı, ama bağlantı olmadığı için sunucuya bildirilemedi.
  notRevoked,
}

class SignedOut extends SessionState {
  const SignedOut([this.notice = SignedOutNotice.none]);
  final SignedOutNotice notice;
}

class SignedIn extends SessionState {
  SignedIn(this.user);
  final StaffUser user;
}

/// Oturumun tek sahibi. Ekranlardaki veri sağlayıcıları her [SignedIn] için sıfırdan kurulur (`app.dart`).
class Session extends ChangeNotifier {
  Session(this.api) {
    api.onSessionExpired = () => _set(const SignedOut(SignedOutNotice.expired));
  }

  final ApiClient api;

  SessionState _state = const Restoring();
  SessionState get state => _state;

  void _set(SessionState next) {
    _state = next;
    notifyListeners();
  }

  Future<void> restore() async {
    _set(const Restoring());
    switch (await api.restoreSession()) {
      case null:
        _set(const SignedOut());
      case Refreshed(:final auth):
        await _enter(auth);
      case RefreshUnavailable(:final error):
        _set(RestoreFailed(error));
      case RefreshRejected():
        break; // onSessionExpired durumu değiştirdi.
    }
  }

  /// Hata [ApiError] olarak çağırana gider.
  Future<void> login(String email, String password) async {
    if (_state case SignedOut(:final notice)
        when notice != SignedOutNotice.none) {
      _set(const SignedOut());
    }
    final auth = await api.login(email, password);
    // Desteklenmeyen rolün token'ı telefona hiç yazılmaz.
    if (auth.user.role.supported) await api.startSession(auth);
    await _enter(auth);
  }

  Future<void> _enter(AuthResult auth) async {
    if (auth.user.role.supported) {
      _set(SignedIn(auth.user));
      return;
    }
    await api.endSession();
    await api.revoke(auth.refreshToken);
    _set(const SignedOut(SignedOutNotice.unsupportedRole));
  }

  /// Ekran hemen kapanır; sunucuya bildirim arkadan gider ve başarısızsa kullanıcıya söylenir.
  Future<void> logout() async {
    final ended = api.endSession();
    const signedOut = SignedOut();
    _set(signedOut);
    final token = await ended;
    if (token == null || await api.revoke(token)) return;
    if (identical(_state, signedOut)) {
      _set(const SignedOut(SignedOutNotice.notRevoked));
    }
  }
}
