import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../auth/auth_models.dart';
import '../../auth/providers.dart';
import '../../l10n/app_localizations.dart';
import 'data.dart';
import 'widgets.dart';

/// Başlangıcı gelmemiş, onay bekleyen randevular; en yakın tarih önce (sıra sunucudan). Onaylama ayrıntı ekranındadır.
class PendingPage extends ConsumerWidget {
  const PendingPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final data = ref.watch(pendingProvider);
    final clinic = ref.watch(clinicInfoProvider);
    final info = clinic.value;
    final pending = data.value;
    final dentist = ref.watch(userProvider).role == StaffRole.dentist;
    Future<void> refresh() => Future.wait([
      ref.read(pendingProvider.notifier).refresh(),
      if (info == null) ref.read(clinicInfoProvider.notifier).refresh(),
    ]);
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.pending),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: refresh,
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: refresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(16),
          children: info == null
              ? [LoadPlaceholder(data: clinic, onRetry: refresh)]
              : pending == null
              ? [LoadPlaceholder(data: data, onRetry: refresh, time: info.time)]
              : [
                  if (data.error != null) ...[
                    LoadErrorBox.of(data, info.time),
                    const SizedBox(height: 12),
                  ],
                  if (dentist) ...[
                    Text(l10n.pendingDentistHint),
                    const SizedBox(height: 12),
                  ],
                  if (pending.items.isEmpty)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 32),
                      child: Text(l10n.noPending, textAlign: TextAlign.center),
                    ),
                  for (final a in pending.items)
                    AppointmentCard(
                      a,
                      time: info.time,
                      showDay: true,
                      dentist: dentist ? null : info.dentistName(a.dentistId),
                    ),
                  if (pending.total > pending.items.length)
                    Padding(
                      padding: const EdgeInsets.all(12),
                      child: Text(
                        l10n.pendingMore(pending.items.length, pending.total),
                        textAlign: TextAlign.center,
                      ),
                    ),
                ],
        ),
      ),
    );
  }
}
