import 'package:material_ui/material_ui.dart' show Color;

import '../../time/clinic_time.dart';

typedef Json = Map<String, dynamic>;

/// Renkler web takvimiyle aynıdır (`calendar.css`): kenar, zemin, metin.
enum AppointmentStatus {
  pending('Pending', Color(0xFFA86B00), Color(0xFFFFEFC2), Color(0xFF7A4E00)),
  confirmed(
    'Confirmed',
    Color(0xFF5B4FD1),
    Color(0xFFE6E1FF),
    Color(0xFF4A3FBF),
  ),
  completed(
    'Completed',
    Color(0xFF1E7F4F),
    Color(0xFFD9F2E3),
    Color(0xFF17663F),
  ),
  noShow('NoShow', Color(0xFFB03A2E), Color(0xFFFBDEDA), Color(0xFF962F25)),
  cancelled(
    'Cancelled',
    Color(0xFF6B6B80),
    Color(0xFFEEEEF3),
    Color(0xFF4A4A5E),
  ),

  /// Sunucuya sonradan eklenen, bu sürümün bilmediği durum.
  unknown('', Color(0xFF6B6B80), Color(0xFFEEEEF3), Color(0xFF4A4A5E));

  const AppointmentStatus(this.apiName, this.edge, this.background, this.ink);
  final String apiName;
  final Color edge;
  final Color background;
  final Color ink;

  static AppointmentStatus parse(Object? value) => values.firstWhere(
    (s) => s != unknown && s.apiName == value,
    orElse: () => unknown,
  );
}

/// İki dilli klinik içeriği; boş İngilizce Türkçeye düşer.
class LocalizedName {
  const LocalizedName(this.tr, this.en);
  factory LocalizedName.fromJson(Json json) =>
      LocalizedName(json['tr'] as String? ?? '', json['en'] as String? ?? '');

  final String tr;
  final String en;

  String of(String lang) => lang == 'en' && en.trim().isNotEmpty ? en : tr;
}

class Appointment {
  const Appointment({
    required this.id,
    required this.patientName,
    required this.patientPhone,
    required this.dentistId,
    required this.unitId,
    required this.treatment,
    required this.start,
    required this.end,
    required this.status,
    required this.source,
    required this.isEmergency,
    required this.isOutsideWorkingHours,
    required this.sessionNo,
    required this.sessionCount,
    required this.version,
  });

  factory Appointment.fromJson(Json json) => Appointment(
    id: json['id'] as String,
    patientName: json['patientName'] as String,
    patientPhone: json['patientPhone'] as String?,
    dentistId: json['dentistId'] as String,
    unitId: json['unitId'] as String,
    treatment: LocalizedName.fromJson(json['treatmentName'] as Json),
    start: parseInstant(json['startUtc']),
    end: parseInstant(json['endUtc']),
    status: AppointmentStatus.parse(json['status']),
    source: json['source'] as String? ?? '',
    isEmergency: json['isEmergency'] as bool? ?? false,
    isOutsideWorkingHours: json['isOutsideWorkingHours'] as bool? ?? false,
    sessionNo: json['sessionNo'] as int?,
    sessionCount: json['sessionCount'] as int?,
    version: json['version'] as String,
  );

  final String id;
  final String patientName;
  final String? patientPhone;
  final String dentistId;
  final String unitId;
  final LocalizedName treatment;
  final DateTime start;
  final DateTime end;
  final AppointmentStatus status;
  final String source;
  final bool isEmergency;
  final bool isOutsideWorkingHours;
  final int? sessionNo;
  final int? sessionCount;

  /// Yazma isteğiyle geri gönderilir; bu arada başkası değiştirdiyse sunucu isteği reddeder.
  final String version;
}

/// API anları UTC'dir. Saat dilimi yazmayan bir metin telefonun saati sanılmasın diye UTC okunur.
DateTime parseInstant(Object? value) {
  final text = value as String;
  final zoned = RegExp(r'(Z|[+-]\d\d:\d\d)$').hasMatch(text);
  return DateTime.parse(zoned ? text : '${text}Z');
}

class AppointmentNote {
  const AppointmentNote(this.author, this.body, this.createdAt);
  factory AppointmentNote.fromJson(Json json) => AppointmentNote(
    json['authorName'] as String? ?? '',
    json['body'] as String,
    parseInstant(json['createdAtUtc']),
  );

  final String author;
  final String body;
  final DateTime createdAt;
}

class AppointmentDetail {
  const AppointmentDetail({
    required this.appointment,
    required this.complaint,
    required this.cancelReason,
    required this.notes,
    required this.hasEmail,
  });

  factory AppointmentDetail.fromJson(Json json) => AppointmentDetail(
    appointment: Appointment.fromJson(json['appointment'] as Json),
    complaint: json['complaintText'] as String?,
    cancelReason: json['cancelReason'] as String?,
    hasEmail: (json['patientEmail'] as String? ?? '').trim().isNotEmpty,
    notes: [
      for (final n in json['notes'] as List)
        AppointmentNote.fromJson(n as Json),
    ],
  );

  final Appointment appointment;
  final String? complaint;
  final String? cancelReason;
  final List<AppointmentNote> notes;

  /// Adresin kendisi ekranda gerekmediği için tutulmaz.
  final bool hasEmail;
}

class PendingAppointments {
  const PendingAppointments(this.total, this.items);
  factory PendingAppointments.fromJson(Json json) => PendingAppointments(
    json['total'] as int,
    [for (final a in json['items'] as List) Appointment.fromJson(a as Json)],
  );

  final int total;

  /// En yakın tarihli ilk 100.
  final List<Appointment> items;
}

class Dentist {
  const Dentist(this.id, this.userId, this.name, {required this.isActive});
  factory Dentist.fromJson(Json json) => Dentist(
    json['id'] as String,
    json['userId'] as String?,
    [
      json['title'] as String? ?? '',
      json['fullName'] as String,
    ].where((p) => p.isNotEmpty).join(' '),
    isActive: json['isActive'] as bool? ?? true,
  );

  final String id;
  final String? userId;
  final String name;
  final bool isActive;
}

/// Randevu ekranlarının ortak klinik bilgisi; hasta verisi içermez.
class ClinicInfo {
  ClinicInfo({
    required this.time,
    required this.dentists,
    required this.unitNames,
  });

  final ClinicTime time;

  /// Pasifler dahil: eski randevularda adları görünür.
  final List<Dentist> dentists;
  final Map<String, String> unitNames;

  String dentistName(String id) =>
      dentists.where((d) => d.id == id).firstOrNull?.name ?? '—';

  bool isLinkedToDentist(String userId) =>
      dentists.any((d) => d.userId == userId);
}
