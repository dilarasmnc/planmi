import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/api_error.dart';
import '../../auth/auth_models.dart';
import '../../auth/providers.dart';
import 'data.dart';
import 'models.dart';

/// Ekranda gösterilecek durum düğmeleri; sunucudaki kuralın aynısı (`AppointmentService.ChangeStatusAsync`). Kesin karar sunucudadır.
List<AppointmentStatus> allowedChanges(
  StaffRole role,
  Appointment a,
  DateTime now,
) {
  final frontDesk =
      role == StaffRole.clinicAdmin || role == StaffRole.receptionist;
  if (!frontDesk && role != StaffRole.dentist) return const [];
  final started = !a.start.isAfter(now);
  return switch (a.status) {
    AppointmentStatus.pending => [
      if (frontDesk) ...[
        AppointmentStatus.confirmed,
        AppointmentStatus.cancelled,
      ],
    ],
    AppointmentStatus.confirmed => [
      if (started) ...[AppointmentStatus.completed, AppointmentStatus.noShow],
      if (frontDesk) AppointmentStatus.cancelled,
    ],
    AppointmentStatus.completed => [if (started) AppointmentStatus.noShow],
    AppointmentStatus.noShow => [if (started) AppointmentStatus.completed],
    AppointmentStatus.cancelled || AppointmentStatus.unknown => const [],
  };
}

enum ChangeResult {
  saved,

  /// Başkası bu arada değiştirmiş (409 `appointment.stale`); güncel hâli okundu.
  stale,

  /// Yanıt gelmedi; randevu yeniden okundu, ekrandaki durum gerçektir.
  lostThenRead,

  /// Yanıt da yeniden okuma da gelmedi; sonuç bilinmiyor.
  unknown,
  rejected,
}

@immutable
class StatusChange {
  const StatusChange({
    this.saving = false,
    this.settling = false,
    this.result,
    this.error,
  });
  final bool saving;

  /// Kayıttan hemen sonra düğmeler değişir; çift dokunmanın ikincisi yeni düğmeye (ör. "Gelmedi") denk gelmesin.
  final bool settling;

  bool get locked => saving || settling;
  final ChangeResult? result;
  final ApiError? error;
}

/// Durum değiştirme. İstek bir kez gönderilir ve kendiliğinden tekrarlanmaz; sonuç belirsizse randevu yeniden okunur.
class StatusChangeNotifier extends Notifier<StatusChange> {
  StatusChangeNotifier(this.id);
  final String id;

  static const settleTime = Duration(milliseconds: 800);
  Timer? _settle;

  @override
  StatusChange build() {
    ref.onDispose(() => _settle?.cancel());
    return const StatusChange();
  }

  Future<void> submit(
    Appointment a,
    AppointmentStatus status, {
    String? reason,
  }) async {
    if (state.locked) return;
    state = const StatusChange(saving: true);
    // Kullanıcı yanıt gelmeden sayfadan çıksa da listeler yenilensin.
    final alive = ref.keepAlive();
    final releaseDetail = ref.read(detailProvider(id).notifier).hold();
    try {
      final result = await _send(a, status, reason);
      if (!ref.mounted) return;
      state = StatusChange(
        settling: true,
        result: result.result,
        error: result.error,
      );
      _settle = Timer(
        settleTime,
        () => state = StatusChange(result: result.result, error: result.error),
      );
      ref.read(appointmentChangesProvider.notifier).notify();
    } finally {
      releaseDetail();
      alive.close();
    }
  }

  Future<StatusChange> _send(
    Appointment a,
    AppointmentStatus status,
    String? reason,
  ) async {
    final detail = ref.read(detailProvider(id).notifier);
    try {
      final json = await ref.read(sessionProvider).api.request(
        'POST',
        '/api/v1/clinic/appointments/$id/status',
        {'version': a.version, 'status': status.apiName, 'reason': reason},
      );
      final saved = AppointmentDetail.fromJson(json as Json);
      if (ref.mounted) detail.put(saved);
      return const StatusChange(result: ChangeResult.saved);
    } on ApiError catch (e) {
      // Sunucunun açık reddinde (4xx) kayıt yapılmamıştır; diğerlerinde yapılmış olabilir.
      final rejected = e.status >= 400 && e.status < 500;
      if (!await _read(detail)) {
        return rejected
            ? StatusChange(result: ChangeResult.rejected, error: e)
            : const StatusChange(result: ChangeResult.unknown);
      }
      if (e.code == 'appointment.stale') {
        return const StatusChange(result: ChangeResult.stale);
      }
      return rejected
          ? StatusChange(result: ChangeResult.rejected, error: e)
          : const StatusChange(result: ChangeResult.lostThenRead);
    } on TypeError {
      return StatusChange(
        result: await _read(detail)
            ? ChangeResult.lostThenRead
            : ChangeResult.unknown,
      );
    }
  }

  Future<bool> _read(DetailNotifier detail) async {
    if (!ref.mounted) return false;
    await detail.reload();
    return ref.mounted && ref.read(detailProvider(id)).error == null;
  }
}

final statusChangeProvider = NotifierProvider.autoDispose
    .family<StatusChangeNotifier, StatusChange, String>(
      StatusChangeNotifier.new,
    );
