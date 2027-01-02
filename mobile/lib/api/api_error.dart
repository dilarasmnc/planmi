/// API'nin ProblemDetails yanıtından veya bağlantı hatasından üretilen hata. Ekrandaki metin `errorText` ile seçilir.
class ApiError implements Exception {
  const ApiError(this.status, this.code);

  /// 0: sunucuya ulaşılamadı veya yanıt PlanMi API'sinden gelmedi.
  final int status;
  final String code;

  static const network = ApiError(0, 'common.network');
  static const unexpected = ApiError(0, 'common.unexpected');

  bool get isOffline => code == network.code;

  @override
  String toString() => 'ApiError($status, $code)';
}
