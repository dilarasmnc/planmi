import '../l10n/app_localizations.dart';
import 'api_error.dart';

/// `errorCode` → kullanıcının dilinde metin. Bilinmeyen kod genel mesaja düşer; kod veya sunucu ayrıntısı ekrana yazılmaz.
String errorText(AppLocalizations l10n, Object error) =>
    switch (error is ApiError ? error.code : null) {
      'common.network' => l10n.errorNetwork,
      'common.tooManyRequests' => l10n.errorTooManyRequests,
      'auth.invalidCredentials' => l10n.errorInvalidCredentials,
      'auth.lockedOut' => l10n.errorLockedOut,
      'auth.userInactive' => l10n.errorUserInactive,
      'auth.clinicSuspended' => l10n.errorClinicSuspended,
      'auth.invalidRefreshToken' ||
      'auth.unauthorized' => l10n.errorSessionExpired,
      'appointment.stale' => l10n.errorAppointmentStale,
      'appointment.invalidTransition' => l10n.errorInvalidTransition,
      'appointment.notStartedYet' => l10n.errorNotStartedYet,
      'appointment.notFound' => l10n.errorAppointmentNotFound,
      'auth.forbidden' => l10n.errorForbidden,
      _ => l10n.errorUnexpected,
    };
