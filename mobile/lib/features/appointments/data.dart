import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../api/loaded.dart';
import '../../auth/auth_models.dart';
import '../../auth/providers.dart';
import '../../time/clinic_time.dart';
import 'models.dart';

class ClinicInfoNotifier extends LoadNotifier<ClinicInfo> {
  @override
  Future<ClinicInfo> fetch() async {
    final api = ref.read(sessionProvider).api;
    final [settings, dentists, units] = await Future.wait([
      api.request('GET', '/api/v1/clinic/settings'),
      api.request('GET', '/api/v1/clinic/dentists?includeInactive=true'),
      api.request('GET', '/api/v1/clinic/units?includeInactive=true'),
    ]);
    return ClinicInfo(
      time: ClinicTime((settings as Json)['timeZoneId'] as String),
      dentists: [for (final d in dentists as List) Dentist.fromJson(d as Json)],
      unitNames: {
        for (final u in (units as List).cast<Json>())
          u['id'] as String: u['name'] as String,
      },
    );
  }
}

final clinicInfoProvider =
    NotifierProvider<ClinicInfoNotifier, Loaded<ClinicInfo>>(
      ClinicInfoNotifier.new,
    );

/// Hekim profiline bağlı olmayan hekim: randevu uçları 403 verir, bu yüzden çağrılmaz ve açıklama gösterilir (web ile aynı).
bool isUnlinkedDentist(StaffUser user, ClinicInfo info) =>
    user.role == StaffRole.dentist && !info.isLinkedToDentist(user.id);

@immutable
class AgendaQuery {
  const AgendaQuery({
    required this.first,
    required this.days,
    required this.dentistId,
    required this.includeCancelled,
  });

  final DateTime first;
  final int days;
  final String? dentistId;
  final bool includeCancelled;

  @override
  bool operator ==(Object other) =>
      other is AgendaQuery &&
      other.first == first &&
      other.days == days &&
      other.dentistId == dentistId &&
      other.includeCancelled == includeCancelled;

  @override
  int get hashCode => Object.hash(first, days, dentistId, includeCancelled);
}

/// Ekrandan çıkan günün verisi bellekte tutulmaz (`autoDispose`).
class AgendaNotifier extends LoadNotifier<List<Appointment>> {
  AgendaNotifier(this.query);
  final AgendaQuery query;

  @override
  Loaded<List<Appointment>> build() {
    ref.listen(appointmentChangesProvider, (_, _) => reload());
    return super.build();
  }

  @override
  Future<List<Appointment>> fetch() async {
    final time = ref.read(clinicInfoProvider).value!.time;
    final uri = Uri(
      path: '/api/v1/clinic/appointments',
      queryParameters: {
        'from': time.startOfDay(query.first).toIso8601String(),
        'to': time
            .startOfDay(addDays(query.first, query.days))
            .toIso8601String(),
        'dentistId': ?query.dentistId,
        if (query.includeCancelled) 'includeCancelled': 'true',
      },
    );
    final json = await ref.read(sessionProvider).api.request('GET', '$uri');
    return [for (final a in json as List) Appointment.fromJson(a as Json)];
  }
}

final agendaProvider = NotifierProvider.autoDispose
    .family<AgendaNotifier, Loaded<List<Appointment>>, AgendaQuery>(
      AgendaNotifier.new,
    );

/// Bu telefondan her kayıt denemesinde artar; listeler ve rozet yeniden okunur.
class AppointmentChanges extends Notifier<int> {
  @override
  int build() => 0;
  void notify() => state++;
}

final appointmentChangesProvider = NotifierProvider<AppointmentChanges, int>(
  AppointmentChanges.new,
);

/// Onay bekleyenler. Hekim yalnızca kendininkileri alır (kural sunucuda).
class PendingNotifier extends LoadNotifier<PendingAppointments> {
  @override
  Loaded<PendingAppointments> build() {
    ref.listen(appointmentChangesProvider, (_, _) => reload());
    return super.build();
  }

  @override
  Future<PendingAppointments> fetch() async => PendingAppointments.fromJson(
    await ref
            .read(sessionProvider)
            .api
            .request('GET', '/api/v1/clinic/appointments/pending')
        as Json,
  );
}

final pendingProvider =
    NotifierProvider.autoDispose<PendingNotifier, Loaded<PendingAppointments>>(
      PendingNotifier.new,
    );

class DetailNotifier extends LoadNotifier<AppointmentDetail> {
  DetailNotifier(this.id);
  final String id;

  /// Kayıt sürerken sayfadan çıkılsa da sonucu yazacak yer kalsın; dönen işlev bırakır.
  void Function() hold() => ref.keepAlive().close;

  @override
  Future<AppointmentDetail> fetch() async => AppointmentDetail.fromJson(
    await ref
            .read(sessionProvider)
            .api
            .request('GET', '/api/v1/clinic/appointments/$id')
        as Json,
  );
}

final detailProvider = NotifierProvider.autoDispose
    .family<DetailNotifier, Loaded<AppointmentDetail>, String>(
      DetailNotifier.new,
    );

enum AgendaView { day, week }

@immutable
class AgendaSelection {
  const AgendaSelection({
    this.view = AgendaView.day,
    this.day,
    this.dentistId,
    this.includeCancelled = false,
  });

  final AgendaView view;

  /// null: klinikte bugün.
  final DateTime? day;
  final String? dentistId;
  final bool includeCancelled;
}

class AgendaSelectionNotifier extends Notifier<AgendaSelection> {
  @override
  AgendaSelection build() => const AgendaSelection();

  void show(AgendaView view, DateTime? day) => state = AgendaSelection(
    view: view,
    day: day,
    dentistId: state.dentistId,
    includeCancelled: state.includeCancelled,
  );

  void filter({required String? dentistId, required bool includeCancelled}) =>
      state = AgendaSelection(
        view: state.view,
        day: state.day,
        dentistId: dentistId,
        includeCancelled: includeCancelled,
      );
}

final agendaSelectionProvider =
    NotifierProvider<AgendaSelectionNotifier, AgendaSelection>(
      AgendaSelectionNotifier.new,
    );

/// Telefonun arama ekranını numarayla açar; aramayı kullanıcı başlatır (arama izni istenmez). Açılamazsa false.
final dialerProvider = Provider<Future<bool> Function(String phone)>(
  (ref) => (phone) async {
    final number = phone.replaceAll(RegExp(r'[^0-9+]'), '');
    try {
      return await launchUrl(Uri(scheme: 'tel', path: number));
    } on PlatformException {
      return false;
    }
  },
);
