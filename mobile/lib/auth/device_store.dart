import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Telefona yazılan HER ŞEY: refresh token ve dil seçimi. Erişim token'ı ve hasta verisi yalnızca bellektedir (KVKK).
abstract interface class DeviceStore {
  Future<String?> readRefreshToken();
  Future<void> writeRefreshToken(String token);
  Future<void> deleteRefreshToken();
  Future<String?> readLanguage();
  Future<void> writeLanguage(String code);
}

/// Android Keystore'daki anahtarla şifrelenir; yedeklenmez ve başka cihaza aktarılmaz (AndroidManifest, data_extraction_rules).
class SecureDeviceStore implements DeviceStore {
  const SecureDeviceStore([this._storage = const FlutterSecureStorage()]);

  static const refreshTokenKey = 'refreshToken';
  static const languageKey = 'language';

  final FlutterSecureStorage _storage;

  /// Keystore anahtarı bozulmuşsa kayıt okunamaz; kayıt yokmuş gibi davranılır ve yeniden giriş istenir.
  Future<String?> _read(String key) async {
    try {
      return await _storage.read(key: key);
    } on PlatformException {
      return null;
    }
  }

  @override
  Future<String?> readRefreshToken() => _read(refreshTokenKey);
  @override
  Future<void> writeRefreshToken(String token) =>
      _storage.write(key: refreshTokenKey, value: token);
  @override
  Future<void> deleteRefreshToken() => _storage.delete(key: refreshTokenKey);
  @override
  Future<String?> readLanguage() => _read(languageKey);
  @override
  Future<void> writeLanguage(String code) =>
      _storage.write(key: languageKey, value: code);
}
