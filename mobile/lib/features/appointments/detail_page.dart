import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/app_localizations.dart';
import '../../time/clinic_time.dart';
import 'data.dart';
import 'models.dart';
import 'status_actions.dart';
import 'status_change.dart';
import 'widgets.dart';

/// Randevu ayrıntısı ve durum değiştirme. Şikâyet ve notlar kapalı gelir: ekranı yanından gören kişi sağlık bilgisini görmesin.
class DetailPage extends ConsumerWidget {
  const DetailPage({super.key, required this.id});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final data = ref.watch(detailProvider(id));
    final clinic = ref.watch(clinicInfoProvider);
    final info = clinic.value;
    final detail = data.value;
    Future<void> refresh() => Future.wait([
      ref.read(detailProvider(id).notifier).refresh(),
      if (info == null) ref.read(clinicInfoProvider.notifier).refresh(),
    ]);
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.appointment),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: refresh,
          ),
        ],
      ),
      // Penceredeki düğmeye çift dokununca ikincisi alttaki "Hastayı ara" gibi bir düğmeye geçmesin.
      body: AbsorbPointer(
        absorbing: ref.watch(statusChangeProvider(id)).locked,
        child: RefreshIndicator(
          onRefresh: refresh,
          // Tembel liste değil: kayıttan sonra yer değişse de açık bölümler ve sonuç bilgisi kurulu kalır.
          child: SingleChildScrollView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: info == null
                  ? [LoadPlaceholder(data: clinic, onRetry: refresh)]
                  : detail == null
                  ? [
                      LoadPlaceholder(
                        data: data,
                        onRetry: refresh,
                        time: info.time,
                      ),
                    ]
                  : [
                      if (data.error != null) ...[
                        LoadErrorBox.of(data, info.time),
                        const SizedBox(height: 12),
                      ],
                      _Summary(detail: detail, info: info),
                      const SizedBox(height: 8),
                      StatusActions(detail: detail),
                      _Complaint(detail.complaint),
                      const SizedBox(height: 8),
                      _Notes(detail.notes, info.time),
                    ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Sistem kodları metne çevrilir; hastanın yazdığı gerekçe `patient.cancelled: …` biçiminde gelir.
String cancelReasonText(AppLocalizations l10n, String reason) {
  const byPatient = 'patient.cancelled';
  if (reason.startsWith('$byPatient: ')) {
    return '${l10n.cancelledByPatient}: ${reason.substring(byPatient.length + 2)}';
  }
  return switch (reason) {
    byPatient => l10n.cancelledByPatient,
    'series.cancelled' => l10n.cancelledWithSeries,
    'dataRequest.approved' => l10n.cancelledByDataRequest,
    _ => reason,
  };
}

class _Summary extends ConsumerWidget {
  const _Summary({required this.detail, required this.info});

  final AppointmentDetail detail;
  final ClinicInfo info;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final lang = Localizations.localeOf(context).languageCode;
    final a = detail.appointment;
    final phone = a.patientPhone;
    final reason = detail.cancelReason;

    Future<void> call() async {
      final messenger = ScaffoldMessenger.of(context);
      if (!await ref.read(dialerProvider)(phone!)) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.callFailed)));
      }
    }

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              a.patientName,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: 8),
            Wrap(spacing: 6, runSpacing: 4, children: appointmentTags(l10n, a)),
            const SizedBox(height: 12),
            _Field(
              l10n.when,
              '${formatDay(info.time.dayOf(a.start), lang)}, '
              '${info.time.hhmm(a.start)}–${info.time.hhmm(a.end)}',
            ),
            _Field(l10n.treatment, a.treatment.of(lang)),
            _Field(l10n.dentist, info.dentistName(a.dentistId)),
            _Field(l10n.unit, info.unitNames[a.unitId] ?? '—'),
            _Field(l10n.source, switch (a.source) {
              'Online' => l10n.sourceOnline,
              'Phone' => l10n.sourcePhone,
              'WalkIn' => l10n.sourceWalkIn,
              'Staff' => l10n.sourceStaff,
              _ => '—',
            }),
            if (reason != null && reason.isNotEmpty)
              _Field(l10n.cancelReason, cancelReasonText(l10n, reason)),
            _Field(l10n.phone, phone ?? l10n.noPhone),
            if (phone != null) ...[
              const SizedBox(height: 4),
              FilledButton.icon(
                onPressed: call,
                icon: const Icon(Icons.call),
                label: Text(l10n.callPatient),
              ),
              const SizedBox(height: 4),
              Text(l10n.callHint, style: Theme.of(context).textTheme.bodySmall),
            ],
          ],
        ),
      ),
    );
  }
}

class _Field extends StatelessWidget {
  const _Field(this.label, this.value);
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => MergeSemantics(
    child: Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: Theme.of(context).textTheme.labelMedium),
          Text(value, style: Theme.of(context).textTheme.bodyLarge),
        ],
      ),
    ),
  );
}

/// Dokununca açılan bölüm; kapalıyken içeriği ekranda da ekran okuyucuda da yoktur.
class _Sensitive extends StatelessWidget {
  const _Sensitive({super.key, required this.title, required this.children});
  final String title;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) => Card(
    clipBehavior: Clip.antiAlias,
    child: ExpansionTile(
      title: Text(title),
      subtitle: children.isEmpty
          ? null
          : Text(AppLocalizations.of(context).tapToShow),
      enabled: children.isNotEmpty,
      showTrailingIcon: children.isNotEmpty,
      expandedCrossAxisAlignment: CrossAxisAlignment.stretch,
      childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
      children: children,
    ),
  );
}

class _Complaint extends StatelessWidget {
  const _Complaint(this.text);
  final String? text;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final text = this.text;
    final empty = text == null || text.isEmpty;
    return _Sensitive(
      key: const Key('complaint'),
      title: empty ? l10n.noComplaint : l10n.complaint,
      children: [if (!empty) Text(text)],
    );
  }
}

class _Notes extends StatelessWidget {
  const _Notes(this.notes, this.time);
  final List<AppointmentNote> notes;
  final ClinicTime time;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final lang = Localizations.localeOf(context).languageCode;
    return _Sensitive(
      key: const Key('notes'),
      title: notes.isEmpty ? l10n.noNotes : l10n.notesCount(notes.length),
      children: [
        for (final n in notes)
          Padding(
            padding: const EdgeInsets.only(bottom: 12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '${n.author} · ${time.dateTime(n.createdAt, lang)}',
                  style: Theme.of(context).textTheme.labelMedium,
                ),
                Text(n.body),
              ],
            ),
          ),
      ],
    );
  }
}
