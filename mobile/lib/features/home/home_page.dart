import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../../api/api_error.dart';
import '../../api/error_text.dart';
import '../../auth/auth_models.dart';
import '../../l10n/app_localizations.dart';
import '../../widgets/language_switch.dart';
import '../../widgets/notice_box.dart';
import 'profile.dart';

/// Oturum açan personelin ana ekranı; randevular F2.3'te gelir.
class HomePage extends ConsumerWidget {
  const HomePage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    final profile = ref.watch(profileProvider);
    final error = profile.error;
    final offline = error is ApiError && error.isOffline;
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.appTitle),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: ref.read(profileProvider.notifier).refresh,
          ),
          IconButton(
            tooltip: l10n.signOut,
            icon: const Icon(Icons.logout),
            onPressed: ref.read(sessionProvider).logout,
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: ref.read(profileProvider.notifier).refresh,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (error != null) ...[
              NoticeBox(
                offline
                    ? l10n.offlineBanner(
                        DateFormat('HH:mm').format(profile.updatedAt),
                      )
                    : errorText(l10n, error),
                kind: offline ? NoticeKind.warning : NoticeKind.error,
              ),
              const SizedBox(height: 16),
            ],
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(profile.user.fullName, style: text.titleLarge),
                    const SizedBox(height: 4),
                    Text(_roleName(l10n, profile.user.role)),
                    Text(profile.user.clinicName),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 16),
            Text(l10n.appointmentsComing, textAlign: TextAlign.center),
            const SizedBox(height: 24),
            const Center(child: LanguageSwitch()),
          ],
        ),
      ),
    );
  }

  static String _roleName(AppLocalizations l10n, StaffRole role) =>
      switch (role) {
        StaffRole.clinicAdmin => l10n.roleClinicAdmin,
        StaffRole.dentist => l10n.roleDentist,
        StaffRole.receptionist => l10n.roleReceptionist,
        StaffRole.superAdmin || StaffRole.unknown => '',
      };
}
