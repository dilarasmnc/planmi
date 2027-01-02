import 'package:material_ui/material_ui.dart';

import '../../api/api_error.dart';
import '../../api/error_text.dart';
import '../../l10n/app_localizations.dart';
import '../../widgets/notice_box.dart';
import 'auth_scaffold.dart';

/// Açılışta telefondaki oturum denenirken, sunucuya ulaşılamazsa da yeniden deneme seçeneğiyle gösterilir.
class RestorePage extends StatelessWidget {
  const RestorePage({super.key, this.error, this.onRetry, this.onSignOut});

  final ApiError? error;
  final VoidCallback? onRetry;
  final VoidCallback? onSignOut;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final error = this.error;
    if (error == null) {
      return Scaffold(
        body: Center(
          child: CircularProgressIndicator(semanticsLabel: l10n.loading),
        ),
      );
    }
    return AuthScaffold(
      children: [
        NoticeBox(
          errorText(l10n, error),
          kind: error.isOffline ? NoticeKind.warning : NoticeKind.error,
        ),
        const SizedBox(height: 12),
        Text(l10n.restoreFailedHelp, textAlign: TextAlign.center),
        const SizedBox(height: 16),
        FilledButton(onPressed: onRetry, child: Text(l10n.retry)),
        const SizedBox(height: 8),
        TextButton(onPressed: onSignOut, child: Text(l10n.signOut)),
      ],
    );
  }
}
