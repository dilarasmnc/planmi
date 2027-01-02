import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:material_ui/material_ui.dart';
import 'package:planmi_staff/app.dart';
import 'package:planmi_staff/auth/auth_models.dart';
import 'package:planmi_staff/auth/session.dart';
import 'package:planmi_staff/features/appointments/models.dart';
import 'package:planmi_staff/features/appointments/status_change.dart';

import 'support.dart';

/// Klinikte pazartesi 04.01.2027 11:00.
final _now = DateTime.utc(2027, 1, 4, 8);
const _past = '2027-01-04T07:00:00Z';
const _future = '2027-01-04T10:00:00Z';
const _detail = '$appointments/a1';
const _status = '$_detail/status';

/// Türkçe metin, İngilizce metin.
typedef _Text = (String, String);
const _Text _confirm = ('Onayla', 'Approve');
const _Text _cancel = ('İptal et', 'Cancel appointment');
const _Text _attended = ('Geldi', 'Attended');
const _Text _noShow = ('Gelmedi', 'No-show');

void main() {
  late MemoryStore store;
  late FakeServer server;
  late Map<String, Object?> item;
  late String? email;

  /// Sunucudaki durum değişikliği.
  void apply(String status, [String? version]) => item = {
    ...item,
    'status': status,
    'version': version ?? '${item['version']}+',
  };

  http.Response detail() => json(200, detailJson(item, email: email));

  setUp(() {
    store = MemoryStore(token: 'refresh-1');
    item = appointmentJson('a1', _future, status: 'Pending');
    email = 'deniz@ornek.test';
  });

  void setServer({String role = 'ClinicAdmin'}) => server = FakeServer({
    refresh: (_) => json(200, authJson(2, role: role)),
    logout: (_) => http.Response('', 204),
    ...clinicHandlers(),
    appointments: (_) => json(200, [if (item['status'] != 'Cancelled') item]),
    pending: (_) {
      final items = [if (item['status'] == 'Pending') item];
      return json(200, {'total': items.length, 'items': items});
    },
    _detail: (_) => detail(),
    _status: (r) {
      final body = jsonDecode(r.body) as Map<String, Object?>;
      if (body['version'] != item['version']) {
        return error(409, 'appointment.stale');
      }
      apply(body['status']! as String);
      return detail();
    },
  });

  String t(_Text x) => store.language == 'en' ? x.$2 : x.$1;
  Finder button(_Text x) => find.descendant(
    of: find.byKey(const Key('statusActions')),
    matching: find.ancestor(
      of: find.text(t(x)),
      matching: find.bySubtype<ButtonStyleButton>(),
    ),
  );
  bool enabled(WidgetTester tester, _Text x) =>
      tester.widget<ButtonStyleButton>(button(x)).onPressed != null;
  final yes = find.byKey(const Key('confirmChange'));
  final info = find.byKey(const Key('emailInfo'));

  Future<void> tap(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.pumpAndSettle();
    await tester.tap(finder);
    await tester.pumpAndSettle();
    await tester.pump(StatusChangeNotifier.settleTime);
  }

  Future<void> openList(WidgetTester tester) async {
    await tester.pumpWidget(
      PlanMiStaffApp(
        session: Session(server.client(store)),
        store: store,
        language: store.language,
        now: () => _now,
      ),
    );
    await tester.pumpAndSettle();
  }

  Future<void> open(WidgetTester tester) async {
    await openList(tester);
    await tap(tester, find.text('Deniz Kurgu'));
  }

  group('düğmeler (sunucu kuralının aynısı)', () {
    const all = AppointmentStatus.values;
    const c = AppointmentStatus.confirmed;
    const x = AppointmentStatus.cancelled;
    const g = AppointmentStatus.completed;
    const n = AppointmentStatus.noShow;
    const desk = {
      AppointmentStatus.pending: ([c, x], [c, x]),
      AppointmentStatus.confirmed: ([x], [g, n, x]),
      AppointmentStatus.completed: (<AppointmentStatus>[], [n]),
      AppointmentStatus.noShow: (<AppointmentStatus>[], [g]),
    };
    const dentist = {
      AppointmentStatus.confirmed: (<AppointmentStatus>[], [g, n]),
      AppointmentStatus.completed: (<AppointmentStatus>[], [n]),
      AppointmentStatus.noShow: (<AppointmentStatus>[], [g]),
    };
    for (final role in StaffRole.values) {
      for (final status in all) {
        test('${role.name} · ${status.name}', () {
          final rules = switch (role) {
            StaffRole.clinicAdmin || StaffRole.receptionist => desk,
            StaffRole.dentist => dentist,
            _ =>
              const <
                AppointmentStatus,
                (List<AppointmentStatus>, List<AppointmentStatus>)
              >{},
          };
          final (before, after) =
              rules[status] ??
              (const <AppointmentStatus>[], const <AppointmentStatus>[]);
          Appointment at(String start) => Appointment.fromJson(
            appointmentJson('a', start, status: status.apiName),
          );
          expect(allowedChanges(role, at(_future), _now), before);
          expect(allowedChanges(role, at(_past), _now), after);
          // Tam başlangıç anında başlamış sayılır (sunucu: StartUtc > now ise reddeder).
          expect(allowedChanges(role, at(_now.toIso8601String()), _now), after);
        });
      }
    }

    for (final (role, start, status, shown) in [
      ('ClinicAdmin', _future, 'Pending', [_confirm, _cancel]),
      ('Receptionist', _past, 'Confirmed', [_attended, _noShow, _cancel]),
      ('Receptionist', _future, 'Confirmed', [_cancel]),
      ('Dentist', _future, 'Pending', <_Text>[]),
      ('Dentist', _future, 'Confirmed', <_Text>[]),
      ('Dentist', _past, 'Confirmed', [_attended, _noShow]),
    ]) {
      for (final lang in ['tr', 'en']) {
        testWidgets('ekranda $role · $status · $start ($lang)', (tester) async {
          store.language = lang;
          item = appointmentJson('a1', start, status: status);
          setServer(role: role);
          await open(tester);
          for (final x in [_confirm, _cancel, _attended, _noShow]) {
            expect(
              button(x),
              shown.contains(x) ? findsOneWidget : findsNothing,
              reason: t(x),
            );
          }
        });
      }
    }
  });

  for (final lang in ['tr', 'en']) {
    testWidgets('onaylama sorulur, sürümle bir kez gönderilir ($lang)', (
      tester,
    ) async {
      store.language = lang;
      setServer();
      await open(tester);
      await tap(tester, button(_confirm));
      expect(
        find.text(
          t((
            'Hastaya e-posta gönderilecek.',
            'The patient will be notified by email.',
          )),
        ),
        findsOneWidget,
      );
      // Vazgeçince istek yok.
      await tap(tester, find.text(t(('Vazgeç', 'Go back'))));
      expect(server.count(_status), 0);

      await tap(tester, button(_confirm));
      await tap(tester, yes);
      expect(server.count(_status), 1);
      expect(server.lastBody(_status), {
        'version': 'v1',
        'status': 'Confirmed',
        'reason': null,
      });
      expect(
        find.text(
          t((
            'Kaydedildi. Randevunun durumu: Onaylı.',
            'Saved. Appointment status: Confirmed.',
          )),
        ),
        findsOneWidget,
      );
      expect(button(_confirm), findsNothing);
      expect(button(_cancel), findsOneWidget);
    });

    testWidgets('409: başkası değiştirdi, güncel durum gösterilir ($lang)', (
      tester,
    ) async {
      store.language = lang;
      setServer();
      await open(tester);
      apply('Confirmed', 'v2');
      await tap(tester, button(_confirm));
      await tap(tester, yes);
      expect(server.count(_status), 1);
      expect(
        find.text(
          t((
            'Randevuyu bu arada başkası değiştirdi; değişikliğiniz kaydedilmedi. Güncel durum: Onaylı.',
            'Someone else changed this appointment in the meantime, so your change was not saved. Current status: Confirmed.',
          )),
        ),
        findsOneWidget,
      );
      expect(button(_confirm), findsNothing);
      // Sonraki işlem yeni sürümle gider.
      await tap(tester, button(_cancel));
      await tap(tester, yes);
      expect(
        (server.lastBody(_status)! as Map<String, Object?>)['version'],
        'v2',
      );
      expect(server.count(_status), 2);
      expect(item['status'], 'Cancelled');
    });

    testWidgets(
      'kayıp yanıt: tekrar gönderilmez, gerçek durum okunur ($lang)',
      (tester) async {
        store.language = lang;
        setServer();
        await open(tester);
        server.handlers[_status] = (r) {
          apply('Confirmed');
          return offline(r);
        };
        await tap(tester, button(_confirm));
        await tap(tester, yes);
        expect(server.count(_status), 1);
        expect(
          find.text(
            t((
              'Sunucunun yanıtı alınamadı, randevu yeniden okundu. Güncel durum: Onaylı.',
              "The server's reply was lost, so the appointment was read again. Current status: Confirmed.",
            )),
          ),
          findsOneWidget,
        );
        expect(button(_confirm), findsNothing);
      },
    );
  }

  testWidgets('kayıp yanıt, kayıt yapılmamış: eski durum ve düğme kalır', (
    tester,
  ) async {
    setServer();
    await open(tester);
    server.handlers[_status] = offline;
    await tap(tester, button(_confirm));
    await tap(tester, yes);
    expect(server.count(_status), 1);
    expect(find.textContaining('Güncel durum: Onay bekliyor.'), findsOneWidget);
    expect(enabled(tester, _confirm), isTrue);
  });

  testWidgets('5xx de belirsizdir: yeniden okunur', (tester) async {
    setServer();
    await open(tester);
    server.handlers[_status] = (_) => http.Response('', 502);
    await tap(tester, button(_confirm));
    await tap(tester, yes);
    expect(server.count(_status), 1);
    expect(find.textContaining('randevu yeniden okundu'), findsOneWidget);
  });

  testWidgets(
    'yanıt da yeniden okuma da yoksa sonuç bilinmiyor; düğmeler kapalı',
    (tester) async {
      setServer();
      await open(tester);
      server.handlers[_status] = offline;
      server.handlers[_detail] = offline;
      await tap(tester, button(_confirm));
      await tap(tester, yes);
      expect(find.textContaining('bilinmiyor'), findsOneWidget);
      expect(enabled(tester, _confirm), isFalse);
      expect(enabled(tester, _cancel), isFalse);
      // Bağlantı gelip yenilenince ekrandaki durum gerçektir.
      apply('Confirmed');
      server.handlers[_detail] = (_) => detail();
      await tap(tester, find.byTooltip('Yenile'));
      expect(find.textContaining('bilinmiyor'), findsNothing);
      expect(enabled(tester, _cancel), isTrue);
      expect(server.count(_status), 1);
    },
  );

  testWidgets('çift dokunma: tek pencere, tek istek', (tester) async {
    setServer();
    await open(tester);
    final gate = Completer<void>();
    final normal = server.handlers[_status]!;
    server.handlers[_status] = (r) async {
      await gate.future;
      return normal(r);
    };
    await tester.ensureVisible(button(_confirm));
    await tester.pumpAndSettle();
    final at = tester.getCenter(button(_confirm));
    await tester.tapAt(at);
    await tester.tapAt(at);
    await tester.pumpAndSettle();
    await tester.tapAt(at);
    await tester.pumpAndSettle();
    expect(yes, findsOneWidget);
    await tester.tap(yes);
    await tester.tap(yes, warnIfMissed: false);
    await tester.pumpAndSettle();
    // Pencere kapanınca altta kalan düğmeler de dokunmaya kapalıdır ("Hastayı ara").
    expect(find.text('Hastayı ara').hitTestable(), findsNothing);
    expect(find.text('Kaydediliyor…'), findsOneWidget);
    expect(enabled(tester, _confirm), isFalse);
    expect(enabled(tester, _cancel), isFalse);
    gate.complete();
    await tester.pumpAndSettle();
    expect(server.count(_status), 1);
  });

  testWidgets('geldi: pencere yok; çift dokunmada tek istek', (tester) async {
    item = appointmentJson('a1', _past);
    setServer(role: 'Dentist');
    await open(tester);
    expect(find.textContaining('memnuniyet anketi'), findsOneWidget);
    await tester.ensureVisible(button(_attended));
    await tester.pumpAndSettle();
    await tester.tap(button(_attended));
    await tester.tap(button(_attended), warnIfMissed: false);
    for (var i = 0; i < 5; i++) {
      await tester.pump(const Duration(milliseconds: 50));
    }
    expect(server.count(_status), 1);
    expect(find.textContaining('durumu: Geldi.'), findsOneWidget);
    // Yanıt hemen geldiyse ikinci dokunma yeni düğmeye de işlemez.
    expect(enabled(tester, _noShow), isFalse);
    await tester.pump(StatusChangeNotifier.settleTime);
    expect(enabled(tester, _noShow), isTrue);
    // Yanlış işaretleme düzeltilebilir.
    await tap(tester, button(_noShow));
    expect(item['status'], 'NoShow');
  });

  for (final lang in ['tr', 'en']) {
    testWidgets('çevrimdışıyken düğmeler kapalı ($lang)', (tester) async {
      store.language = lang;
      setServer();
      await open(tester);
      server.handlers[_detail] = offline;
      await tap(tester, find.byTooltip(t(('Yenile', 'Refresh'))));
      expect(enabled(tester, _confirm), isFalse);
      expect(enabled(tester, _cancel), isFalse);
      expect(
        find.text(
          t((
            'Bağlantı yokken değişiklik yapılamaz. Yenileyip tekrar deneyin.',
            'Changes cannot be made while offline. Refresh and try again.',
          )),
        ),
        findsOneWidget,
      );
      await tester.tap(button(_confirm), warnIfMissed: false);
      await tester.pumpAndSettle();
      expect(yes, findsNothing);
      expect(server.count(_status), 0);
      server.handlers[_detail] = (_) => detail();
      await tap(tester, find.byTooltip(t(('Yenile', 'Refresh'))));
      expect(enabled(tester, _confirm), isTrue);
    });
  }

  for (final (code, text) in [
    ('appointment.invalidTransition', 'Randevu bu duruma geçirilemez.'),
    (
      'appointment.notStartedYet',
      'Randevu saati gelmeden "geldi" veya "gelmedi" işaretlenemez.',
    ),
  ]) {
    testWidgets('sunucu reddi: $code', (tester) async {
      item = appointmentJson('a1', _past);
      setServer();
      await open(tester);
      server.handlers[_status] = (_) => error(409, code);
      await tap(tester, button(_attended));
      expect(find.text(text), findsOneWidget);
      expect(server.count(_status), 1);
    });
  }

  group('iptal penceresi', () {
    testWidgets('gerekçe isteğe bağlı ve en fazla 500 karakter', (
      tester,
    ) async {
      setServer();
      await open(tester);
      await tap(tester, button(_cancel));
      expect(find.text('Randevu iptal edilsin mi?'), findsOneWidget);
      expect(find.text('Hastaya e-posta gönderilecek.'), findsOneWidget);
      // Sunucu UTF-16 uzunluğuna bakar; emoji iki sayılır ve ortadan bölünmez.
      await tester.enterText(
        find.byKey(const Key('cancelReason')),
        '${'a' * 499}😀b',
      );
      await tester.pumpAndSettle();
      expect(find.text('499/500'), findsOneWidget);
      await tester.enterText(
        find.byKey(const Key('cancelReason')),
        '  Hekim hasta ',
      );
      await tap(tester, yes);
      expect(
        (server.lastBody(_status)! as Map<String, Object?>)['reason'],
        'Hekim hasta',
      );
      expect(find.byKey(const Key('statusActions')), findsNothing);
      expect(find.textContaining('durumu: İptal.'), findsOneWidget);
    });

    testWidgets('boş gerekçe gönderilmez', (tester) async {
      setServer();
      await open(tester);
      await tap(tester, button(_cancel));
      await tap(tester, yes);
      expect(server.lastBody(_status), {
        'version': 'v1',
        'status': 'Cancelled',
        'reason': null,
      });
    });

    testWidgets('e-postası olmayan hasta', (tester) async {
      email = null;
      setServer();
      await open(tester);
      for (final x in [_confirm, _cancel]) {
        await tap(tester, button(x));
        expect(
          tester.widget<Text>(info).data,
          'Hastaya e-posta gönderilmeyecek: kayıtlı e-postası yok.',
        );
        await tap(tester, find.text('Vazgeç'));
      }
    });

    testWidgets('saati geçmiş randevuda e-posta gitmez', (tester) async {
      item = appointmentJson('a1', _past);
      setServer();
      await open(tester);
      await tap(tester, button(_cancel));
      expect(
        tester.widget<Text>(info).data,
        'Hastaya e-posta gönderilmeyecek: randevunun saati geçti.',
      );
    });
  });

  group('onay bekleyenler', () {
    for (final lang in ['tr', 'en']) {
      testWidgets('rozet, tarih, onaylayınca düşer ($lang)', (tester) async {
        store.language = lang;
        setServer();
        await openList(tester);
        final tip = find.byTooltip(
          t(('Onay bekleyenler: 1', 'Awaiting approval: 1')),
        );
        expect(
          find.descendant(of: find.byType(Badge), matching: find.text('1')),
          findsOneWidget,
        );
        await tap(tester, tip);
        expect(
          find.textContaining(t(('04.01.2027', '04/01/2027'))),
          findsOneWidget,
        );
        await tap(tester, find.text('Deniz Kurgu'));
        await tap(tester, button(_confirm));
        await tap(tester, yes);
        await tester.tap(find.byType(BackButton));
        await tester.pumpAndSettle();
        expect(find.text('Deniz Kurgu'), findsNothing);
        expect(
          find.text(
            t((
              'Onay bekleyen randevu yok.',
              'No appointments are awaiting approval.',
            )),
          ),
          findsOneWidget,
        );
        await tester.tap(find.byType(BackButton));
        await tester.pumpAndSettle();
        expect(
          find.byTooltip(t(('Onay bekleyenler: 0', 'Awaiting approval: 0'))),
          findsOneWidget,
        );
        expect(
          find.descendant(of: find.byType(Badge), matching: find.text('0')),
          findsNothing,
        );
        // Gün listesi de yeni durumu gösterir.
        expect(find.textContaining(t(('Onaylı', 'Confirmed'))), findsWidgets);
      });
    }

    testWidgets('sunucunun sırası korunur; toplam listeden uzunsa yazılır', (
      tester,
    ) async {
      setServer();
      server.handlers[pending] = (_) => json(200, {
        'total': 130,
        'items': [
          appointmentJson('b1', '2027-01-05T07:00:00Z', patient: 'Önce Gelen'),
          appointmentJson('b2', '2027-02-05T07:00:00Z', patient: 'Sonra Gelen'),
        ],
      });
      await openList(tester);
      expect(find.text('130'), findsOneWidget);
      await tap(tester, find.byTooltip('Onay bekleyenler: 130'));
      expect(
        tester.getTopLeft(find.text('Önce Gelen')).dy,
        lessThan(tester.getTopLeft(find.text('Sonra Gelen')).dy),
      );
      expect(
        find.text('En yakın 2 randevu gösteriliyor (toplam 130).'),
        findsOneWidget,
      );
    });

    testWidgets('sayı okunamazsa rozet yok; ekranda hata', (tester) async {
      setServer();
      server.handlers[pending] = offline;
      await openList(tester);
      await tap(tester, find.byTooltip('Onay bekleyenler'));
      expect(find.text('Yeniden dene'), findsOneWidget);
    });

    testWidgets('hekim görür, onaylayamaz', (tester) async {
      setServer(role: 'Dentist');
      await openList(tester);
      await tap(tester, find.byTooltip('Onay bekleyenler: 1'));
      expect(
        find.text('Randevuları klinik yöneticisi veya sekreter onaylar.'),
        findsOneWidget,
      );
      await tap(tester, find.text('Deniz Kurgu'));
      expect(find.byKey(const Key('statusActions')), findsNothing);
    });
  });

  testWidgets('kayıt sürerken sayfadan çıkılsa da liste yenilenir', (
    tester,
  ) async {
    setServer();
    await open(tester);
    final gate = Completer<void>();
    final normal = server.handlers[_status]!;
    server.handlers[_status] = (r) async {
      await gate.future;
      return normal(r);
    };
    await tap(tester, button(_confirm));
    await tap(tester, yes);
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();
    expect(find.byTooltip('Onay bekleyenler: 1'), findsOneWidget);
    gate.complete();
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(find.byTooltip('Onay bekleyenler: 0'), findsOneWidget);
    expect(server.count(_status), 1);
  });

  testWidgets('kayıttan önce başlamış okuma yeni durumun üstüne yazmaz', (
    tester,
  ) async {
    setServer();
    await open(tester);
    await tap(tester, button(_confirm));
    final old = detail();
    final gate = Completer<http.Response>();
    server.handlers[_detail] = (_) => gate.future;
    // Pencere açıkken arkadaki ekran yenileniyor.
    final refreshButton = tester.widget<IconButton>(
      find.widgetWithIcon(IconButton, Icons.refresh, skipOffstage: false).last,
    );
    refreshButton.onPressed!();
    await tap(tester, yes);
    expect(item['status'], 'Confirmed');
    gate.complete(old);
    await tester.pumpAndSettle();
    expect(find.textContaining('durumu: Onaylı.'), findsOneWidget);
    expect(button(_confirm), findsNothing);
  });

  testWidgets('kayıt sürerken çıkış: hata yok, hasta ekranda kalmaz', (
    tester,
  ) async {
    setServer();
    await open(tester);
    final gate = Completer<void>();
    final normal = server.handlers[_status]!;
    server.handlers[_status] = (r) async {
      await gate.future;
      return normal(r);
    };
    await tap(tester, button(_confirm));
    await tap(tester, yes);
    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();
    await tap(tester, find.byTooltip('Hesabım'));
    await tap(tester, find.text('Çıkış yap'));
    gate.complete();
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(find.text('Personel girişi'), findsOneWidget);
    expect(find.text('Deniz Kurgu'), findsNothing);
  });
}
