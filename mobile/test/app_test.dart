import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:material_ui/material_ui.dart';
import 'package:planmi_staff/app.dart';
import 'package:planmi_staff/auth/session.dart';
import 'package:planmi_staff/widgets/notice_box.dart';

import 'support.dart';

void main() {
  late MemoryStore store;
  late FakeServer server;

  setUp(() {
    store = MemoryStore();
    server = FakeServer({
      login: (_) => json(200, authJson(1)),
      refresh: (_) => json(200, authJson(2)),
      ...clinicHandlers(),
      logout: (_) => http.Response('', 204),
    });
  });

  Future<void> open(WidgetTester tester, {bool settle = true}) async {
    await tester.pumpWidget(
      PlanMiStaffApp(
        session: Session(server.client(store)),
        store: store,
        language: store.language,
      ),
    );
    if (settle) await tester.pumpAndSettle();
  }

  Future<void> signIn(WidgetTester tester) async {
    await tester.enterText(find.byKey(const Key('email')), ' a@b.test ');
    await tester.enterText(find.byKey(const Key('password')), 'gizli');
    await tester.pump();
    await tester.ensureVisible(find.byKey(const Key('signIn')));
    await tester.tap(find.byKey(const Key('signIn')));
    await tester.pumpAndSettle();
  }

  Future<void> signOut(WidgetTester tester) async {
    await tester.tap(find.byTooltip('Hesabım'));
    await tester.pumpAndSettle();
    expect(find.text('Ayşe Yönetici'), findsOneWidget);
    expect(find.text('Klinik yöneticisi'), findsOneWidget);
    await tester.tap(find.text('Çıkış yap'));
  }

  testWidgets(
    'varsayılan dil telefondan bağımsız Türkçedir; seçim telefona yazılır',
    (tester) async {
      tester.platformDispatcher.localesTestValue = const [Locale('en', 'US')];
      addTearDown(tester.platformDispatcher.clearLocalesTestValue);
      await open(tester);
      expect(find.text('Personel girişi'), findsOneWidget);
      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();
      expect(find.text('Staff sign-in'), findsOneWidget);
      expect(store.language, 'en');
    },
  );

  testWidgets('boş alanla giriş düğmesi kapalı', (tester) async {
    await open(tester);
    FilledButton button() => tester.widget(find.byKey(const Key('signIn')));
    expect(button().onPressed, isNull);
    await tester.enterText(find.byKey(const Key('email')), 'a@b.test');
    await tester.pump();
    expect(button().onPressed, isNull);
    await tester.enterText(find.byKey(const Key('password')), 'x');
    await tester.pump();
    expect(button().onPressed, isNotNull);
  });

  testWidgets('giriş ve çıkış', (tester) async {
    await open(tester);
    await signIn(tester);
    expect(server.lastBody(login), {'email': 'a@b.test', 'password': 'gizli'});
    expect(find.text('Randevular'), findsOneWidget);
    await signOut(tester);
    await tester.pumpAndSettle();
    expect(find.text('Personel girişi'), findsOneWidget);
    expect(find.text('Randevular'), findsNothing);
    expect(find.text('gizli'), findsNothing);
    expect(store.token, isNull);
  });

  testWidgets('şifre gizlidir, istenince görünür', (tester) async {
    await open(tester);
    TextField field() => tester.widget(find.byKey(const Key('password')));
    expect(field().obscureText, isTrue);
    await tester.tap(find.byTooltip('Şifreyi göster'));
    await tester.pump();
    expect(field().obscureText, isFalse);
    expect(find.byTooltip('Şifreyi gizle'), findsOneWidget);
  });

  for (final (code, status, tr, en) in [
    (
      'auth.invalidCredentials',
      401,
      'E-posta veya şifre hatalı.',
      'Incorrect email or password.',
    ),
    (
      'auth.lockedOut',
      401,
      'Çok fazla hatalı deneme yapıldı. Lütfen 15 dakika sonra yeniden deneyin.',
      'Too many failed attempts. Please try again in 15 minutes.',
    ),
    (
      'auth.userInactive',
      403,
      'Hesabınız pasif. Klinik yöneticinizle görüşün.',
      'Your account is inactive. Please contact your clinic administrator.',
    ),
    (
      'auth.clinicSuspended',
      403,
      'Kliniğinizin hesabı askıya alınmış.',
      "Your clinic's account is suspended.",
    ),
    (
      'common.tooManyRequests',
      429,
      'Çok fazla deneme yapıldı. Lütfen biraz bekleyin.',
      'Too many attempts. Please wait a moment.',
    ),
    (
      'yeni.bilinmeyenKod',
      409,
      'Beklenmeyen bir sorun oluştu. Lütfen yeniden deneyin.',
      'Something went wrong. Please try again.',
    ),
  ]) {
    testWidgets('hata kodu $code iki dilde anlaşılır metin olur', (
      tester,
    ) async {
      server.handlers[login] = (_) => error(status, code);
      await open(tester);
      await signIn(tester);
      expect(find.text(tr), findsOneWidget);
      await tester.ensureVisible(find.text('English'));
      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();
      expect(find.text(en), findsOneWidget);
      expect(find.textContaining('sunucu ayrıntısı'), findsNothing);
      expect(find.textContaining(code), findsNothing);
    });
  }

  testWidgets('bağlantı yokken giriş: hata görünür, yazılanlar kaybolmaz', (
    tester,
  ) async {
    server.handlers[login] = offline;
    await open(tester);
    await signIn(tester);
    expect(
      find.text('Sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edin.'),
      findsOneWidget,
    );
    server.handlers[login] = (_) => json(200, authJson(1));
    await tester.tap(find.byKey(const Key('signIn')));
    await tester.pumpAndSettle();
    expect(find.text('Randevular'), findsOneWidget);
  });

  testWidgets('süper admin açıklama görür, token iptal edilir', (tester) async {
    server.handlers[login] = (_) => json(200, authJson(1, role: 'SuperAdmin'));
    await open(tester);
    await signIn(tester);
    expect(
      find.textContaining('yalnızca klinik personeli içindir'),
      findsOneWidget,
    );
    expect(server.count(logout), 1);
    expect(store.token, isNull);
  });

  testWidgets('açılışta bağlantı yoksa yeniden denenir', (tester) async {
    store.token = 'refresh-1';
    server.handlers[refresh] = offline;
    await open(tester);
    expect(find.textContaining('Oturumunuz açık kaldı'), findsOneWidget);
    server.handlers[refresh] = (_) => json(200, authJson(2));
    await tester.tap(find.text('Yeniden dene'));
    await tester.pumpAndSettle();
    expect(find.text('Randevular'), findsOneWidget);
  });

  testWidgets('açılışta yükleniyor göstergesi', (tester) async {
    store.token = 'refresh-1';
    final gate = Completer<http.Response>();
    server.handlers[refresh] = (_) => gate.future;
    await open(tester, settle: false);
    await tester.pump();
    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    gate.complete(json(200, authJson(2)));
    await tester.pumpAndSettle();
    expect(find.text('Randevular'), findsOneWidget);
  });

  testWidgets(
    'oturum içinde bağlantı kopunca veri bantla kalır, gelince bant kalkar',
    (tester) async {
      await open(tester);
      await signIn(tester);
      server.handlers[appointments] = offline;
      await tester.tap(find.byTooltip('Yenile'));
      await tester.pumpAndSettle();
      expect(
        find.textContaining(
          RegExp(r'^Bağlantı yok, son güncelleme \d\d:\d\d$'),
        ),
        findsOneWidget,
      );
      expect(find.text('Randevular'), findsOneWidget);
      server.handlers[appointments] = (_) => json(200, <Object>[]);
      await tester.tap(find.byTooltip('Yenile'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Bağlantı yok'), findsNothing);
      expect(find.byType(NoticeBox), findsNothing);
    },
  );

  testWidgets('oturum başka yerden kapatılınca giriş ekranı nedeniyle açılır', (
    tester,
  ) async {
    await open(tester);
    await signIn(tester);
    server.handlers[appointments] = (_) => http.Response('', 401);
    server.handlers[refresh] = (_) => error(401, 'auth.invalidRefreshToken');
    await tester.tap(find.byTooltip('Yenile'));
    await tester.pumpAndSettle();
    expect(
      find.text('Oturumunuz sona erdi. Lütfen yeniden giriş yapın.'),
      findsOneWidget,
    );
    expect(find.text('Randevular'), findsNothing);
  });

  testWidgets('bağlantısız çıkış uyarısı', (tester) async {
    await open(tester);
    await signIn(tester);
    server.handlers[logout] = offline;
    await signOut(tester);
    await tester.pumpAndSettle();
    expect(find.textContaining('sunucuya bildirilemedi'), findsOneWidget);
  });

  for (final lang in ['tr', 'en']) {
    testWidgets(
      'erişilebilirlik ($lang): küçük ekran, iki kat yazı, kontrast, dokunma alanı',
      (tester) async {
        final semantics = tester.ensureSemantics();
        tester.view.physicalSize = const Size(320, 640);
        tester.view.devicePixelRatio = 1;
        tester.platformDispatcher.textScaleFactorTestValue = 2;
        addTearDown(tester.view.reset);
        addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
        Future<void> audit() async {
          expect(tester.takeException(), isNull);
          await expectLater(tester, meetsGuideline(textContrastGuideline));
          await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
          await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
        }

        store.language = lang;
        server.handlers[login] = (_) => error(401, 'auth.invalidCredentials');
        await open(tester);
        await audit();
        await signIn(tester);
        await audit();
        server.handlers[login] = (_) => json(200, authJson(1));
        await signIn(tester);
        server.handlers[appointments] = offline;
        await tester.tap(find.byIcon(Icons.refresh));
        await tester.pumpAndSettle();
        await audit();
        semantics.dispose();
      },
    );
  }
}
