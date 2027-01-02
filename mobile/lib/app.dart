import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import 'auth/device_store.dart';
import 'auth/providers.dart';
import 'auth/session.dart';
import 'features/account/account_page.dart';
import 'features/appointments/agenda_page.dart';
import 'features/appointments/detail_page.dart';
import 'features/appointments/pending_page.dart';
import 'features/auth/login_page.dart';
import 'features/auth/restore_page.dart';
import 'l10n/app_localizations.dart';
import 'theme/app_theme.dart';
import 'widgets/language_switch.dart';

class PlanMiStaffApp extends StatefulWidget {
  const PlanMiStaffApp({
    super.key,
    required this.session,
    required this.store,
    this.language,
    this.now = DateTime.now,
  });

  final Session session;
  final DeviceStore store;

  /// Telefonda kayıtlı seçim. Dil telefondan algılanmaz; seçim yoksa Türkçedir (web ile aynı kural).
  final String? language;

  /// Şimdiki an; testte değiştirilir.
  final DateTime Function() now;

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
            nowProvider.overrideWithValue(widget.now),
            if (state is SignedIn) userProvider.overrideWithValue(state.user),
          ],
          child: switch (state) {
            SignedIn() => _SignedInApp(locale: _locale),
            _ => _SignedOutApp(
              locale: _locale,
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
                SignedIn() => null,
              },
            ),
          },
        );
      },
    ),
  );
}

String _title(BuildContext context) => AppLocalizations.of(context).appTitle;

class _SignedOutApp extends StatelessWidget {
  const _SignedOutApp({required this.locale, required this.home});

  final Locale locale;
  final Widget? home;

  @override
  Widget build(BuildContext context) => MaterialApp(
    onGenerateTitle: _title,
    theme: buildAppTheme(),
    locale: locale,
    localizationsDelegates: AppLocalizations.localizationsDelegates,
    supportedLocales: AppLocalizations.supportedLocales,
    home: home,
  );
}

class _SignedInApp extends StatefulWidget {
  const _SignedInApp({required this.locale});

  final Locale locale;

  @override
  State<_SignedInApp> createState() => _SignedInAppState();
}

class _SignedInAppState extends State<_SignedInApp> {
  // Oturum başına bir yönlendirici. Adreslerde yalnızca randevu kimliği bulunur, hasta bilgisi yazılmaz.
  final _router = GoRouter(
    overridePlatformDefaultLocation: true,
    initialLocation: '/',
    routes: [
      GoRoute(
        path: '/',
        builder: (_, _) => const AgendaPage(),
        routes: [
          GoRoute(path: 'pending', builder: (_, _) => const PendingPage()),
          GoRoute(path: 'account', builder: (_, _) => const AccountPage()),
          GoRoute(
            path: 'appointment/:id',
            builder: (_, state) => DetailPage(id: state.pathParameters['id']!),
          ),
        ],
      ),
    ],
  );

  @override
  void dispose() {
    _router.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => MaterialApp.router(
    onGenerateTitle: _title,
    theme: buildAppTheme(),
    locale: widget.locale,
    localizationsDelegates: AppLocalizations.localizationsDelegates,
    supportedLocales: AppLocalizations.supportedLocales,
    routerConfig: _router,
  );
}
