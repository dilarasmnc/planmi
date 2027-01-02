import 'package:material_ui/material_ui.dart';

import 'l10n/app_localizations.dart';
import 'theme/app_theme.dart';

class PlanMiStaffApp extends StatelessWidget {
  /// Dil telefondan algılanmaz; varsayılan her zaman Türkçedir (web ile aynı kural).
  const PlanMiStaffApp({super.key, this.locale = const Locale('tr')});

  final Locale locale;

  @override
  Widget build(BuildContext context) => MaterialApp(
    onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
    theme: buildAppTheme(),
    locale: locale,
    localizationsDelegates: AppLocalizations.localizationsDelegates,
    supportedLocales: AppLocalizations.supportedLocales,
    home: const WelcomePage(),
  );
}

/// F2.1 iskelet ekranı; F2.2'de yerini giriş ekranı alır.
class WelcomePage extends StatelessWidget {
  const WelcomePage({super.key});

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: Text(l10n.appTitle)),
      body: Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Column(
            children: [
              Text(
                l10n.welcomeTitle,
                style: text.headlineSmall,
                textAlign: TextAlign.center,
              ),
              const SizedBox(height: 12),
              Text(
                l10n.welcomeBody,
                style: text.bodyLarge,
                textAlign: TextAlign.center,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
