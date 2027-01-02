import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../api/api_error.dart';
import '../../api/error_text.dart';
import '../../api/loaded.dart';
import '../../l10n/app_localizations.dart';
import '../../theme/app_theme.dart';
import '../../time/clinic_time.dart';
import '../../widgets/notice_box.dart';
import 'models.dart';

class AppointmentCard extends StatelessWidget {
  const AppointmentCard(
    this.a, {
    super.key,
    required this.time,
    this.dentist,
    this.showDay = false,
  });

  final Appointment a;
  final ClinicTime time;
  final String? dentist;

  /// Birden çok günün karışık olduğu listelerde tarih de yazılır.
  final bool showDay;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    final lang = Localizations.localeOf(context).languageCode;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: () => context.push('/appointment/${a.id}'),
        child: Container(
          width: double.infinity,
          decoration: BoxDecoration(
            border: Border(left: BorderSide(color: a.status.edge, width: 4)),
          ),
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                [
                  if (showDay) formatDay(time.dayOf(a.start), lang),
                  '${time.hhmm(a.start)}–${time.hhmm(a.end)}',
                ].join(', '),
                style: text.labelLarge,
              ),
              Text(
                a.patientName,
                style: text.titleMedium?.copyWith(
                  decoration:
                      a.status == AppointmentStatus.noShow ||
                          a.status == AppointmentStatus.cancelled
                      ? TextDecoration.lineThrough
                      : null,
                ),
              ),
              Text(a.treatment.of(lang)),
              if (dentist != null) Text(dentist!),
              const SizedBox(height: 6),
              Wrap(
                spacing: 6,
                runSpacing: 4,
                children: appointmentTags(l10n, a),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

String statusText(AppLocalizations l10n, AppointmentStatus status) =>
    switch (status) {
      AppointmentStatus.pending => l10n.statusPending,
      AppointmentStatus.confirmed => l10n.statusConfirmed,
      AppointmentStatus.completed => l10n.statusCompleted,
      AppointmentStatus.noShow => l10n.statusNoShow,
      AppointmentStatus.cancelled => l10n.statusCancelled,
      AppointmentStatus.unknown => l10n.statusUnknown,
    };

class Tag extends StatelessWidget {
  const Tag(
    this.text, {
    super.key,
    required this.background,
    required this.ink,
  });

  Tag.status(AppLocalizations l10n, AppointmentStatus status, {super.key})
    : text = statusText(l10n, status),
      background = status.background,
      ink = status.ink;

  const Tag.flag(this.text, {super.key})
    : background = AppColors.secondary,
      ink = const Color(0xFF7A3D00);

  final String text;
  final Color background;
  final Color ink;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
    decoration: BoxDecoration(
      color: background,
      borderRadius: BorderRadius.circular(12),
    ),
    child: Text(
      text,
      style: TextStyle(color: ink, fontSize: 12, fontWeight: FontWeight.w700),
    ),
  );
}

List<Widget> appointmentTags(AppLocalizations l10n, Appointment a) => [
  Tag.status(l10n, a.status),
  if (a.isEmergency) Tag.flag(l10n.emergency),
  if (a.isOutsideWorkingHours) Tag.flag(l10n.outsideHours),
  if (a.sessionNo case final no?)
    Tag(
      l10n.sessionOf(no, a.sessionCount ?? no),
      background: AppColors.background,
      ink: AppColors.text,
    ),
];

/// Yükleme hatası: bağlantı yoksa ve ekranda veri varsa son güncelleme saati (klinik saatiyle), aksi halde nedeni.
class LoadErrorBox extends StatelessWidget {
  const LoadErrorBox({
    super.key,
    required this.error,
    required this.updatedAt,
    required this.time,
  });

  LoadErrorBox.of(Loaded<Object?> data, this.time, {super.key})
    : error = data.error!,
      updatedAt = data.value == null ? null : data.updatedAt;

  final ApiError error;
  final DateTime? updatedAt;
  final ClinicTime? time;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final shown = updatedAt;
    final time = this.time;
    return NoticeBox(
      error.isOffline && shown != null && time != null
          ? l10n.offlineBanner(time.hhmm(shown))
          : errorText(l10n, error),
      kind: error.isOffline ? NoticeKind.warning : NoticeKind.error,
    );
  }
}

/// Veri yokken: yükleniyor veya hata + yeniden dene. Aşağı çekmek de yeniler.
class LoadPlaceholder extends StatelessWidget {
  const LoadPlaceholder({
    super.key,
    required this.data,
    required this.onRetry,
    this.time,
  });

  final Loaded<Object?> data;
  final VoidCallback onRetry;
  final ClinicTime? time;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    if (data.error == null) {
      return Padding(
        padding: const EdgeInsets.all(48),
        child: Center(
          child: CircularProgressIndicator(semanticsLabel: l10n.loading),
        ),
      );
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        LoadErrorBox.of(data, time),
        const SizedBox(height: 12),
        FilledButton(
          onPressed: data.loading ? null : onRetry,
          child: Text(data.loading ? l10n.loading : l10n.retry),
        ),
      ],
    );
  }
}
