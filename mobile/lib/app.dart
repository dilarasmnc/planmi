import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'auth/device_store.dart';
import 'auth/session.dart';
import 'features/auth/login_page.dart';
import 'features/auth/restore_page.dart';
import 'features/home/home_page.dart';
import 'features/home/profile.dart';
import 'l10n/app_localizations.dart';
import 'theme/app_theme.dart';
import 'widgets/language_switch.dart';

class PlanMiStaffApp extends StatefulWidget {
  const PlanMiStaffApp({
    super.key,
    required this.session,
    required this.store,
    this.language,
  });

  final Session session;
  final DeviceStore store;

  /// Telefonda kayıtlı seçim. Dil telefondan algılanmaz; seçim yoksa Türkçedir (web ile aynı kural).
  final String? language;

  @override
  State<PlanMiStaffApp> createState() => _PlanMiStaffAppState();
}

class _PlanMiStaffAppState extends State<PlanMiStaffApp> {
  late Locale _locale = Locale(widget.language == 'en' ? 'en' : 'tr');

  @override
  void initState() {
    super.initState();
    unawaited(widget.session.restore());
  }

  void _changeLanguage(String code) {
    setState(() => _locale = Locale(code));
    // Kaydedilemezse seçim bu açılış için geçerlidir.
    unawaited(widget.store.writeLanguage(code).catchError((_) {}));
  }

  @override
  Widget build(BuildContext context) => LanguageScope(
    change: _changeLanguage,
    child: ListenableBuilder(
      listenable: widget.session,
      builder: (context, _) {
        final state = widget.session.state;
        // Her oturum kendi ProviderScope'u ve Navigator'ı ile başlar: önceki hesabın verisi, açık sayfası veya penceresi kalamaz.
        return ProviderScope(
          key: state is SignedIn
              ? ObjectKey(state)
              : const ValueKey('signedOut'),
          overrides: [
            sessionProvider.overrideWithValue(widget.session),
            if (state is SignedIn)
              initialUserProvider.overrideWithValue(state.user),
          ],
          child: MaterialApp(
            onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
            theme: buildAppTheme(),
            locale: _locale,
            localizationsDelegates: AppLocalizations.localizationsDelegates,
            supportedLocales: AppLocalizations.supportedLocales,
            home: switch (state) {
              Restoring() => const RestorePage(),
              RestoreFailed(:final error) => RestorePage(
                error: error,
                onRetry: widget.session.restore,
                onSignOut: widget.session.logout,
              ),
              SignedOut(:final notice) => LoginPage(
                notice: notice,
                onLogin: widget.session.login,
              ),
              SignedIn() => const HomePage(),
            },
          ),
        );
      },
    ),
  );
}
