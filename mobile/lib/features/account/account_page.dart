import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../auth/auth_models.dart';
import '../../auth/providers.dart';
import '../../l10n/app_localizations.dart';
import '../../widgets/language_switch.dart';

class AccountPage extends ConsumerWidget {
  const AccountPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final user = ref.watch(userProvider);
    return Scaffold(
      appBar: AppBar(title: Text(l10n.account)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    user.fullName,
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 4),
                  Text(_roleName(l10n, user.role)),
                  Text(user.clinicName),
                ],
              ),
            ),
          ),
          const SizedBox(height: 24),
          const Center(child: LanguageSwitch()),
          const SizedBox(height: 24),
          OutlinedButton.icon(
            onPressed: ref.read(sessionProvider).logout,
            icon: const Icon(Icons.logout),
            label: Text(l10n.signOut),
          ),
        ],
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
