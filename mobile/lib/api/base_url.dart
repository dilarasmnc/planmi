/// Derlemede `--dart-define=API_BASE_URL=...` ile verilir. Yayın derlemesi yalnızca https kabul eder; düz http yalnızca geliştirmede ve
/// yalnızca telefonun kendisine (`adb reverse` ile bilgisayardaki API'ye) gider, şifre ağda açık taşınmaz.
Uri parseBaseUrl(String value, {required bool release}) {
  final uri = Uri.tryParse(value.replaceFirst(RegExp(r'/+$'), ''));
  final local = uri?.scheme == 'http' && uri?.host == 'localhost';
  final ok =
      uri != null &&
      uri.host.isNotEmpty &&
      uri.userInfo.isEmpty &&
      (uri.scheme == 'https' || (local && !release));
  if (!ok) {
    throw ArgumentError(
      'API_BASE_URL geçersiz: yayın derlemesinde https gerekir.',
    );
  }
  return uri;
}
