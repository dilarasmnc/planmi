import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../auth/auth_models.dart';
import '../../auth/providers.dart';
import '../../l10n/app_localizations.dart';
import '../../time/clinic_time.dart';
import '../../widgets/notice_box.dart';
import 'data.dart';
import 'models.dart';
import 'widgets.dart';

/// Günün veya haftanın randevuları (yalnızca okuma).
class AgendaPage extends ConsumerStatefulWidget {
  const AgendaPage({super.key});

  @override
  ConsumerState<AgendaPage> createState() => _AgendaPageState();
}

class _AgendaPageState extends ConsumerState<AgendaPage> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    // Cepten çıkan telefonda eski liste güncel sanılmasın.
    _lifecycle = AppLifecycleListener(onResume: _refresh);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  AgendaQuery? _query() {
    final info = ref.read(clinicInfoProvider).value;
    if (info == null || isUnlinkedDentist(ref.read(userProvider), info)) {
      return null;
    }
    final s = ref.read(agendaSelectionProvider);
    final day = s.day ?? info.time.dayOf(ref.read(nowProvider)());
    final week = s.view == AgendaView.week;
    return AgendaQuery(
      first: week ? mondayOf(day) : day,
      days: week ? 7 : 1,
      dentistId: s.dentistId,
      includeCancelled: s.includeCancelled,
    );
  }

  Future<void> _refresh() async {
    final query = _query();
    await Future.wait([
      ref.read(clinicInfoProvider.notifier).refresh(),
      if (query != null) ref.read(agendaProvider(query).notifier).refresh(),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final user = ref.watch(userProvider);
    final clinic = ref.watch(clinicInfoProvider);
    ref.watch(agendaSelectionProvider);
    final info = clinic.value;
    final query = _query();
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.appointments),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: _refresh,
          ),
          IconButton(
            tooltip: l10n.account,
            icon: const Icon(Icons.account_circle_outlined),
            onPressed: () => context.push('/account'),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _refresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: info == null
              ? [LoadPlaceholder(data: clinic, onRetry: _refresh)]
              : query == null
              ? [NoticeBox(l10n.dentistNotLinked, kind: NoticeKind.info)]
              : [
                  _Controls(info: info, query: query),
                  if (user.role != StaffRole.dentist) _Filters(info: info),
                  const SizedBox(height: 12),
                  ..._content(l10n, user, info, query),
                ],
        ),
      ),
    );
  }

  List<Widget> _content(
    AppLocalizations l10n,
    StaffUser user,
    ClinicInfo info,
    AgendaQuery query,
  ) {
    final agenda = ref.watch(agendaProvider(query));
    final items = agenda.value;
    if (items == null) {
      return [
        LoadPlaceholder(data: agenda, onRetry: _refresh, time: info.time),
      ];
    }
    final lang = Localizations.localeOf(context).languageCode;
    final byDay = <DateTime, List<Appointment>>{};
    for (final a in items) {
      final day = info.time.dayOf(a.start);
      // Gece yarısını aşan randevu önceki günden taşıyorsa ilk günde görünür.
      (byDay[day.isBefore(query.first) ? query.first : day] ??= []).add(a);
    }
    Widget card(Appointment a) => _AppointmentCard(
      a,
      time: info.time,
      dentist: user.role == StaffRole.dentist
          ? null
          : info.dentistName(a.dentistId),
    );
    return [
      if (agenda.error != null) ...[
        LoadErrorBox.of(agenda, info.time),
        const SizedBox(height: 12),
      ],
      if (items.isEmpty)
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 32),
          child: Text(
            query.days == 1 ? l10n.noAppointmentsDay : l10n.noAppointmentsWeek,
            textAlign: TextAlign.center,
          ),
        )
      else if (query.days == 1)
        for (final a in items) card(a)
      else
        for (var i = 0; i < query.days; i++) ...[
          _DayHeader(
            label: formatDay(addDays(query.first, i), lang),
            count: byDay[addDays(query.first, i)]?.length ?? 0,
            onTap: () => ref
                .read(agendaSelectionProvider.notifier)
                .show(AgendaView.day, addDays(query.first, i)),
          ),
          for (final a in byDay[addDays(query.first, i)] ?? const []) card(a),
        ],
    ];
  }
}

/// Gün/hafta seçimi ve tarihte gezinme.
class _Controls extends ConsumerWidget {
  const _Controls({required this.info, required this.query});

  final ClinicInfo info;
  final AgendaQuery query;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final lang = Localizations.localeOf(context).languageCode;
    final selection = ref.read(agendaSelectionProvider.notifier);
    final week = query.days == 7;
    final view = week ? AgendaView.week : AgendaView.day;
    final today = info.time.dayOf(ref.read(nowProvider)());
    final showsToday =
        !today.isBefore(query.first) &&
        today.isBefore(addDays(query.first, query.days));
    final label = week
        ? '${formatDate(query.first, lang)} – ${formatDate(addDays(query.first, 6), lang)}'
        : formatDay(query.first, lang);

    Future<void> pick() async {
      final picked = await showDatePicker(
        context: context,
        // en_GB: gün-ay sırası ve pazartesiden başlayan hafta.
        locale: lang == 'en' ? const Locale('en', 'GB') : const Locale('tr'),
        initialEntryMode: DatePickerEntryMode.calendarOnly,
        initialDate: query.first,
        currentDate: today,
        firstDate: DateTime.utc(today.year - 5),
        lastDate: DateTime.utc(today.year + 3),
      );
      if (picked != null) {
        selection.show(
          view,
          DateTime.utc(picked.year, picked.month, picked.day),
        );
      }
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SegmentedButton<AgendaView>(
          showSelectedIcon: false,
          segments: [
            ButtonSegment(value: AgendaView.day, label: Text(l10n.viewDay)),
            ButtonSegment(value: AgendaView.week, label: Text(l10n.viewWeek)),
          ],
          selected: {view},
          onSelectionChanged: (s) => selection.show(
            s.first,
            // Haftadan güne dönerken bugün bu haftadaysa bugün açılır.
            week && showsToday ? null : query.first,
          ),
        ),
        const SizedBox(height: 8),
        Row(
          children: [
            IconButton(
              tooltip: week ? l10n.previousWeek : l10n.previousDay,
              icon: const Icon(Icons.chevron_left),
              onPressed: () =>
                  selection.show(view, addDays(query.first, -query.days)),
            ),
            Expanded(
              child: TextButton(
                onPressed: pick,
                child: Text(
                  label,
                  textAlign: TextAlign.center,
                  semanticsLabel: '$label, ${l10n.pickDate}',
                ),
              ),
            ),
            IconButton(
              tooltip: week ? l10n.nextWeek : l10n.nextDay,
              icon: const Icon(Icons.chevron_right),
              onPressed: () =>
                  selection.show(view, addDays(query.first, query.days)),
            ),
          ],
        ),
        if (!showsToday)
          Center(
            child: TextButton(
              onPressed: () => selection.show(view, null),
              child: Text(week ? l10n.thisWeek : l10n.today),
            ),
          ),
      ],
    );
  }
}

/// Yalnızca yönetici ve sekreter; hekim zaten yalnızca kendi randevularını alır (kural sunucuda).
class _Filters extends ConsumerWidget {
  const _Filters({required this.info});
  final ClinicInfo info;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final s = ref.watch(agendaSelectionProvider);
    final selection = ref.read(agendaSelectionProvider.notifier);
    final options = info.dentists.where(
      (d) => d.isActive || d.id == s.dentistId,
    );
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const SizedBox(height: 8),
        DropdownButtonFormField<String?>(
          key: const Key('dentistFilter'),
          initialValue: options.any((d) => d.id == s.dentistId)
              ? s.dentistId
              : null,
          isExpanded: true,
          itemHeight: null,
          decoration: InputDecoration(labelText: l10n.dentist),
          items: [
            DropdownMenuItem(child: Text(l10n.allDentists)),
            for (final d in options)
              DropdownMenuItem(value: d.id, child: Text(d.name)),
          ],
          onChanged: (id) => selection.filter(
            dentistId: id,
            includeCancelled: s.includeCancelled,
          ),
        ),
        const SizedBox(height: 4),
        FilterChip(
          label: Text(l10n.showCancelled),
          selected: s.includeCancelled,
          onSelected: (on) =>
              selection.filter(dentistId: s.dentistId, includeCancelled: on),
        ),
      ],
    );
  }
}

class _DayHeader extends StatelessWidget {
  const _DayHeader({
    required this.label,
    required this.count,
    required this.onTap,
  });

  final String label;
  final int count;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => InkWell(
    onTap: onTap,
    child: ConstrainedBox(
      constraints: const BoxConstraints(minHeight: 48),
      child: Row(
        children: [
          Expanded(
            child: Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 8,
              children: [
                Text(label, style: Theme.of(context).textTheme.titleSmall),
                Text(AppLocalizations.of(context).appointmentCount(count)),
              ],
            ),
          ),
          const Icon(Icons.chevron_right),
        ],
      ),
    ),
  );
}

class _AppointmentCard extends StatelessWidget {
  const _AppointmentCard(this.a, {required this.time, this.dentist});

  final Appointment a;
  final ClinicTime time;
  final String? dentist;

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
                '${time.hhmm(a.start)}–${time.hhmm(a.end)}',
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
