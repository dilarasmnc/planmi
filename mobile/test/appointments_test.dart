import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:material_ui/material_ui.dart';
import 'package:planmi_staff/app.dart';
import 'package:planmi_staff/auth/session.dart';
import 'package:planmi_staff/features/appointments/agenda_page.dart';
import 'package:planmi_staff/features/appointments/data.dart';
import 'package:planmi_staff/features/appointments/models.dart';
import 'package:url_launcher_platform_interface/link.dart';
import 'package:url_launcher_platform_interface/url_launcher_platform_interface.dart';

import 'support.dart';

/// Klinikte pazartesi 04.01.2027 11:00.
final _now = DateTime.utc(2027, 1, 4, 8);

void main() {
  late MemoryStore store;
  late FakeServer server;
  late DateTime now;
  late List<Map<String, Object?>> items;

  /// Sunucu gibi süzer: tarih aralığı, hekim, iptaller.
  http.Response list(http.Request r) {
    final q = r.url.queryParameters;
    final from = DateTime.parse(q['from']!);
    final to = DateTime.parse(q['to']!);
    return json(200, [
      for (final a in items)
        if (DateTime.parse(a['startUtc']! as String).isBefore(to) &&
            DateTime.parse(a['endUtc']! as String).isAfter(from) &&
            (q['dentistId'] == null || q['dentistId'] == a['dentistId']) &&
            (q['includeCancelled'] == 'true' || a['status'] != 'Cancelled'))
          a,
    ]);
  }

  setUp(() {
    now = _now;
    store = MemoryStore(token: 'refresh-1');
    items = [
      appointmentJson('a1', '2027-01-04T06:00:00Z'),
      appointmentJson(
        'a2',
        '2027-01-04T07:00:00Z',
        patient: 'Ada Örnek',
        dentist: 'd2',
        status: 'Pending',
        emergency: true,
        outside: true,
        session: 2,
      ),
      appointmentJson(
        'a3',
        '2027-01-04T08:00:00Z',
        patient: 'İptal Eden',
        status: 'Cancelled',
      ),
      appointmentJson(
        'a4',
        '2027-01-06T10:00:00Z',
        patient: 'Çarşamba Hastası',
      ),
    ];
  });

  void setServer({
    String role = 'ClinicAdmin',
    String timeZone = 'Europe/Istanbul',
    String? linkedUser = userId,
  }) {
    server = FakeServer({
      login: (_) => json(200, authJson(1, role: role)),
      refresh: (_) => json(200, authJson(2, role: role)),
      logout: (_) => http.Response('', 204),
      ...clinicHandlers(timeZone: timeZone, linkedUser: linkedUser),
      appointments: list,
    });
    for (final a in items) {
      server.handlers['$appointments/${a['id']}'] = (_) =>
          json(200, detailJson(a));
    }
  }

  Future<void> open(WidgetTester tester, {bool settle = true}) async {
    await tester.pumpWidget(
      PlanMiStaffApp(
        session: Session(server.client(store)),
        store: store,
        language: store.language,
        now: () => now,
      ),
    );
    if (settle) await tester.pumpAndSettle();
  }

  Future<void> tap(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.pumpAndSettle();
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  Map<String, String> lastQuery() => server.requests
      .lastWhere((r) => r.url.path == appointments)
      .url
      .queryParameters;

  testWidgets(
    'gün görünümü: klinik gününün sınırlarıyla istenir, saat klinik saatidir',
    (tester) async {
      setServer();
      await open(tester);
      expect(lastQuery(), {
        'from': '2027-01-03T21:00:00.000Z',
        'to': '2027-01-04T21:00:00.000Z',
      });
      expect(find.text('Pazartesi 04.01.2027'), findsOneWidget);
      expect(find.text('09:00–09:30'), findsOneWidget);
      expect(find.text('Deniz Kurgu'), findsOneWidget);
      expect(find.text('Dt. Elif Kaya'), findsOneWidget);
      for (final tag in ['Onay bekliyor', 'Acil', 'Mesai dışı', 'Seans 2/3']) {
        expect(find.text(tag), findsOneWidget, reason: tag);
      }
      expect(find.text('İptal Eden'), findsNothing);
    },
  );

  testWidgets('klinik başka saat dilimindeyse gün ve saatler onunkidir', (
    tester,
  ) async {
    // 04.01 08:00Z: Auckland'da 21:00; 06.01 10:00Z → 23:00.
    setServer(timeZone: 'Pacific/Auckland');
    await open(tester);
    expect(lastQuery()['from'], '2027-01-03T11:00:00.000Z');
    expect(find.text('19:00–19:30'), findsOneWidget);
    await tap(tester, find.text('Deniz Kurgu'));
    expect(find.text('Pazartesi 04.01.2027, 19:00–19:30'), findsOneWidget);
  });

  testWidgets('klinikte gün değişmişse telefonda dün olsa da yeni gün açılır', (
    tester,
  ) async {
    now = DateTime.utc(2027, 1, 5, 21, 30); // Klinikte 06.01 00:30
    setServer();
    await open(tester);
    expect(find.text('Çarşamba 06.01.2027'), findsOneWidget);
    expect(find.text('Çarşamba Hastası'), findsOneWidget);
  });

  testWidgets('hafta görünümü günlere böler; gün başlığı günü açar', (
    tester,
  ) async {
    setServer();
    await open(tester);
    await tap(tester, find.text('Hafta'));
    expect(lastQuery(), {
      'from': '2027-01-03T21:00:00.000Z',
      'to': '2027-01-10T21:00:00.000Z',
    });
    expect(find.text('04.01.2027 – 10.01.2027'), findsOneWidget);
    expect(find.text('2 randevu'), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Çarşamba 06.01.2027'), 200);
    await tap(tester, find.text('Çarşamba 06.01.2027'));
    expect(find.text('Çarşamba Hastası'), findsOneWidget);
    expect(find.text('Deniz Kurgu'), findsNothing);
    await tap(tester, find.text('Bugün'));
    expect(find.text('Deniz Kurgu'), findsOneWidget);
  });

  testWidgets('gezinme ve boş durum', (tester) async {
    setServer();
    await open(tester);
    await tap(tester, find.byTooltip('Sonraki gün'));
    expect(find.text('Salı 05.01.2027'), findsOneWidget);
    expect(find.text('Bu gün için randevu yok.'), findsOneWidget);
    await tap(tester, find.text('Hafta'));
    await tap(tester, find.byTooltip('Sonraki hafta'));
    expect(find.text('Bu hafta için randevu yok.'), findsOneWidget);
    await tap(tester, find.byTooltip('Önceki hafta'));
    expect(find.text('04.01.2027 – 10.01.2027'), findsOneWidget);
  });

  testWidgets('takvimden gün seçilir', (tester) async {
    setServer();
    await open(tester);
    await tap(tester, find.text('Pazartesi 04.01.2027'));
    await tester.tap(find.text('6'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Tamam'));
    await tester.pumpAndSettle();
    expect(find.text('Çarşamba 06.01.2027'), findsOneWidget);
  });

  for (final role in ['ClinicAdmin', 'Receptionist']) {
    testWidgets('$role hekime göre süzer ve iptalleri gösterir', (
      tester,
    ) async {
      setServer(role: role);
      await open(tester);
      await tap(tester, find.byKey(const Key('dentistFilter')));
      expect(find.text('Dt. Eski Hekim'), findsNothing, reason: 'pasif hekim');
      await tester.tap(find.text('Baran Yeni').last);
      await tester.pumpAndSettle();
      expect(lastQuery()['dentistId'], 'd2');
      expect(find.text('Ada Örnek'), findsOneWidget);
      expect(find.text('Deniz Kurgu'), findsNothing);
      await tap(tester, find.byKey(const Key('dentistFilter')));
      await tester.tap(find.text('Tüm hekimler').last);
      await tester.pumpAndSettle();
      expect(lastQuery().containsKey('dentistId'), isFalse);
      await tap(tester, find.text('İptalleri göster'));
      expect(lastQuery()['includeCancelled'], 'true');
      expect(find.text('İptal Eden'), findsOneWidget);
    });
  }

  testWidgets('hekimde süzgeç yok; istek hekim kimliği taşımaz', (
    tester,
  ) async {
    setServer(role: 'Dentist');
    await open(tester);
    expect(find.byKey(const Key('dentistFilter')), findsNothing);
    expect(find.text('İptalleri göster'), findsNothing);
    expect(lastQuery().containsKey('dentistId'), isFalse);
  });

  testWidgets(
    'profile bağlı olmayan hekim açıklama görür, randevu ucu çağrılmaz',
    (tester) async {
      setServer(role: 'Dentist', linkedUser: null);
      await open(tester);
      expect(
        find.textContaining('hekim profiline bağlı değil'),
        findsOneWidget,
      );
      expect(server.count(appointments), 0);
    },
  );

  testWidgets('yükleniyor, sonra liste', (tester) async {
    setServer();
    final gate = Completer<void>();
    server.handlers[appointments] = (r) async {
      await gate.future;
      return list(r);
    };
    await open(tester, settle: false);
    for (var i = 0; i < 5; i++) {
      await tester.pump(const Duration(milliseconds: 50));
    }
    expect(find.text('Randevular'), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    gate.complete();
    await tester.pumpAndSettle();
    expect(find.text('Deniz Kurgu'), findsOneWidget);
  });

  testWidgets('hata ve yeniden deneme', (tester) async {
    setServer();
    server.handlers[appointments] = (_) => error(500, 'common.unexpected');
    await open(tester);
    expect(find.textContaining('Beklenmeyen bir sorun'), findsOneWidget);
    server.handlers[appointments] = list;
    await tap(tester, find.text('Yeniden dene'));
    expect(find.text('Deniz Kurgu'), findsOneWidget);
  });

  testWidgets(
    'klinik bilgisi alınamazsa veya saat dilimi bilinmiyorsa yanlış saat yerine hata',
    (tester) async {
      setServer(timeZone: 'Yok/Boyle');
      await open(tester);
      expect(find.textContaining('Beklenmeyen bir sorun'), findsOneWidget);
      expect(server.count(appointments), 0);
    },
  );

  testWidgets(
    'aşağı çekince yenilenir; bağlantı koparsa veri klinik saatli bantla kalır',
    (tester) async {
      setServer();
      await open(tester);
      items.add(
        appointmentJson('a9', '2027-01-04T09:00:00Z', patient: 'Yeni Gelen'),
      );
      Future<void> pull() async {
        await tester.fling(find.byType(ListView), const Offset(0, 400), 1000);
        await tester.pumpAndSettle();
      }

      await pull();
      await tester.scrollUntilVisible(find.text('Yeni Gelen'), 200);
      expect(find.text('Yeni Gelen'), findsOneWidget);
      await tester.drag(find.byType(ListView), const Offset(0, 2000));
      await tester.pumpAndSettle();

      server.handlers[appointments] = offline;
      now = _now.add(const Duration(hours: 1));
      await pull();
      expect(find.text('Bağlantı yok, son güncelleme 11:00'), findsOneWidget);
      expect(find.text('Deniz Kurgu'), findsOneWidget);
      server.handlers[appointments] = list;
      await pull();
      expect(find.textContaining('Bağlantı yok'), findsNothing);
    },
  );

  testWidgets('uygulama öne gelince liste yenilenir', (tester) async {
    setServer();
    await open(tester);
    final before = server.count(appointments);
    for (final s in [
      AppLifecycleState.inactive,
      AppLifecycleState.hidden,
      AppLifecycleState.paused,
      AppLifecycleState.hidden,
      AppLifecycleState.inactive,
      AppLifecycleState.resumed,
    ]) {
      tester.binding.handleAppLifecycleStateChanged(s);
    }
    await tester.pumpAndSettle();
    expect(server.count(appointments), before + 1);
  });

  testWidgets('ayrıntı: şikâyet ve notlar dokununca açılır', (tester) async {
    setServer();
    await open(tester);
    await tap(tester, find.text('Deniz Kurgu'));
    expect(find.text('Pazartesi 04.01.2027, 09:00–09:30'), findsOneWidget);
    expect(find.text('Kanal tedavisi'), findsOneWidget);
    expect(find.text('Ünite 1'), findsOneWidget);
    expect(find.textContaining('sızlıyor'), findsNothing);
    expect(find.text('Film çekildi'), findsNothing);
    await tap(tester, find.text('Şikâyet'));
    expect(find.text('Soğuk içince sızlıyor'), findsOneWidget);
    await tap(tester, find.text('Notlar (1)'));
    expect(find.text('Film çekildi'), findsOneWidget);
    // Not 03.01 21:30Z'de yazıldı: klinikte ertesi gün.
    expect(find.text('Elif Kaya · 04.01.2027 00:30'), findsOneWidget);
    await tap(tester, find.text('Şikâyet'));
    expect(find.textContaining('sızlıyor'), findsNothing);
  });

  testWidgets('ayrıntı: telefon, şikâyet ve not yoksa', (tester) async {
    setServer();
    final a = appointmentJson('a1', '2027-01-04T06:00:00Z', phone: null);
    server.handlers['$appointments/a1'] = (_) =>
        json(200, detailJson(a, complaint: null, notes: false));
    await open(tester);
    await tap(tester, find.text('Deniz Kurgu'));
    expect(find.text('Kayıtlı telefon yok'), findsOneWidget);
    expect(find.text('Hastayı ara'), findsNothing);
    expect(find.text('Şikâyet yazılmamış'), findsOneWidget);
    expect(find.text('Not yok'), findsOneWidget);
  });

  for (final (reason, text) in [
    ('patient.cancelled', 'Hasta iptal etti'),
    (
      'patient.cancelled: şehir dışındayım',
      'Hasta iptal etti: şehir dışındayım',
    ),
    ('series.cancelled', 'Tedavi serisiyle birlikte iptal edildi'),
    ('dataRequest.approved', 'Veri silme talebi nedeniyle iptal edildi'),
    ('Hekim hasta', 'Hekim hasta'),
  ]) {
    testWidgets('iptal gerekçesi: $reason', (tester) async {
      setServer();
      server.handlers['$appointments/a1'] = (_) =>
          json(200, detailJson(items.first, cancelReason: reason));
      await open(tester);
      await tap(tester, find.text('Deniz Kurgu'));
      expect(find.text(text), findsOneWidget);
    });
  }

  testWidgets(
    'arama düğmesi telefonun arama ekranını açar; açılamazsa söyler',
    (tester) async {
      final launcher = _FakeLauncher();
      UrlLauncherPlatform.instance = launcher;
      setServer();
      await open(tester);
      await tap(tester, find.text('Deniz Kurgu'));
      await tap(tester, find.text('Hastayı ara'));
      expect(launcher.urls, ['tel:05550000001']);
      launcher.result = false;
      await tap(tester, find.text('Hastayı ara'));
      expect(find.text('Arama ekranı açılamadı.'), findsOneWidget);
    },
  );

  testWidgets('silinen veya başkasına ait randevu: eski veri ekranda kalmaz', (
    tester,
  ) async {
    setServer();
    await open(tester);
    await tap(tester, find.text('Deniz Kurgu'));
    server.handlers['$appointments/a1'] = offline;
    await tap(tester, find.byTooltip('Yenile').last);
    expect(find.text('Bağlantı yok, son güncelleme 11:00'), findsOneWidget);
    expect(find.text('Kanal tedavisi'), findsOneWidget);
    server.handlers['$appointments/a1'] = (_) =>
        error(404, 'appointment.notFound');
    await tap(tester, find.byTooltip('Yenile').last);
    expect(find.textContaining('Randevu bulunamadı'), findsOneWidget);
    expect(find.text('Deniz Kurgu'), findsNothing);
  });

  group('hasta verisi', () {
    /// Ayrıntı açıkken bellekteki hasta verisine zayıf başvurular.
    Future<List<WeakReference<Object>>> openDetail(WidgetTester tester) async {
      setServer();
      await open(tester);
      final container = ProviderScope.containerOf(
        tester.element(find.byType(AgendaPage)),
      );
      final list = container
          .read(
            agendaProvider(
              AgendaQuery(
                first: DateTime.utc(2027, 1, 4),
                days: 1,
                dentistId: null,
                includeCancelled: false,
              ),
            ),
          )
          .value!;
      await tap(tester, find.text('Deniz Kurgu'));
      await tap(tester, find.text('Şikâyet'));
      final detail = container.read(detailProvider('a1')).value!;
      expect(detail.complaint, isNotNull);
      return [
        WeakReference<Object>(container),
        WeakReference<Object>(list),
        WeakReference<Object>(list.first),
        WeakReference<Object>(detail),
        WeakReference<Object>(detail.notes.first),
      ];
    }

    /// Çöp toplayıcıyı zorlar; hâlâ tutulan nesne varsa adını döner.
    Future<List<String>> stillAlive(
      WidgetTester tester,
      List<WeakReference<Object>> refs,
    ) async {
      await tester.pump(const Duration(seconds: 1));
      await tester.runAsync(() async {
        for (var i = 0; i < 60 && refs.any((r) => r.target != null); i++) {
          for (var j = 0; j < 20; j++) {
            List<int>.filled(1 << 18, j);
          }
          await Future<void>.delayed(const Duration(milliseconds: 5));
        }
      });
      return [for (final r in refs) ?r.target?.runtimeType.toString()];
    }

    void expectNothingLeft() {
      for (final text in [
        'Deniz Kurgu',
        'Ada Örnek',
        'Soğuk içince sızlıyor',
      ]) {
        expect(find.text(text, skipOffstage: false), findsNothing);
      }
    }

    testWidgets('çıkışta bellekten silinir, telefona yazılmaz', (tester) async {
      final refs = await openDetail(tester);
      // Ölçüm anlamlı mı: oturum açıkken aynı çöp toplama hiçbirini silmez.
      expect(await stillAlive(tester, refs), hasLength(refs.length));
      expect(store.token, 'refresh-2');
      expect(store.language, isNull);
      await tester.tap(find.byType(BackButton));
      await tester.pumpAndSettle();
      await tap(tester, find.byTooltip('Hesabım'));
      await tap(tester, find.text('Çıkış yap'));
      expect(find.text('Personel girişi'), findsOneWidget);
      expectNothingLeft();
      expect(store.token, isNull);
      expect(await stillAlive(tester, refs), isEmpty);
    });

    testWidgets('oturum bitince açık ayrıntı kapanır ve bellekten silinir', (
      tester,
    ) async {
      final refs = await openDetail(tester);
      server.handlers['$appointments/a1'] = (_) => http.Response('', 401);
      server.handlers[refresh] = (_) => error(401, 'auth.invalidRefreshToken');
      await tap(tester, find.byTooltip('Yenile').last);
      expect(find.textContaining('Oturumunuz sona erdi'), findsOneWidget);
      expectNothingLeft();
      expect(await stillAlive(tester, refs), isEmpty);
    });

    testWidgets('yeni oturum önceki hesabın gününü ve süzgecini devralmaz', (
      tester,
    ) async {
      setServer();
      await open(tester);
      await tap(tester, find.text('Hafta'));
      await tap(tester, find.byTooltip('Hesabım'));
      await tap(tester, find.text('Çıkış yap'));
      await tester.enterText(find.byKey(const Key('email')), 'b@b.test');
      await tester.enterText(find.byKey(const Key('password')), 'x');
      await tester.pump();
      await tap(tester, find.byKey(const Key('signIn')));
      expect(find.text('Pazartesi 04.01.2027'), findsOneWidget);
    });
  });

  test('bilinmeyen durum çökme değildir; boş İngilizce ad Türkçeye düşer', () {
    expect(AppointmentStatus.parse('YeniDurum'), AppointmentStatus.unknown);
    expect(AppointmentStatus.parse(null), AppointmentStatus.unknown);
    expect(const LocalizedName('Dolgu', ' ').of('en'), 'Dolgu');
    expect(const LocalizedName('Dolgu', 'Filling').of('en'), 'Filling');
  });

  for (final lang in ['tr', 'en']) {
    testWidgets(
      'küçük ekran, iki kat yazı, kontrast ve dokunma alanı ($lang)',
      (tester) async {
        final semantics = tester.ensureSemantics();
        tester.view.physicalSize = const Size(320, 640);
        tester.view.devicePixelRatio = 1;
        tester.platformDispatcher.textScaleFactorTestValue = 2;
        addTearDown(tester.view.reset);
        addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
        store.language = lang;
        items.first['patientName'] = 'Muhammed Abdurrahman Karahasanoğulları';
        for (final (i, s) in ['Completed', 'NoShow', 'YeniDurum'].indexed) {
          items.add(appointmentJson('s$i', '2027-01-04T1$i:00:00Z', status: s));
        }
        setServer();
        server.handlers[pending] = (_) => json(200, {
          'total': 130,
          'items': [items[1]],
        });
        Future<void> audit(String where) async {
          expect(tester.takeException(), isNull, reason: where);
          await expectLater(
            tester,
            meetsGuideline(textContrastGuideline),
            reason: where,
          );
          await expectLater(
            tester,
            meetsGuideline(androidTapTargetGuideline),
            reason: where,
          );
          await expectLater(
            tester,
            meetsGuideline(labeledTapTargetGuideline),
            reason: where,
          );
        }

        /// Listenin tamamını ekran ekran gezer.
        Future<void> auditAll(String where) async {
          final list = find
              .byWidgetPredicate(
                (w) => w is ListView || w is SingleChildScrollView,
              )
              .last;
          await tester.drag(list, const Offset(0, 9000));
          await tester.pumpAndSettle();
          final position = tester
              .state<ScrollableState>(
                find
                    .descendant(of: list, matching: find.byType(Scrollable))
                    .first,
              )
              .position;
          for (var at = 0.0; ; at += 400) {
            position.jumpTo(at.clamp(0, position.maxScrollExtent));
            await tester.pumpAndSettle();
            // Üst kenarda yarısı kesilen düğme küçük görünür (yanlış alarm): tamamı görünecek kadar geri kaydırılır.
            final top = tester.getTopLeft(list).dy;
            final buttons = find.descendant(
              of: list,
              matching: find.bySubtype<ButtonStyleButton>(),
            );
            for (final e in buttons.evaluate()) {
              final box = tester.getRect(find.byWidget(e.widget));
              if (box.top < top && box.bottom > top) {
                position.jumpTo(position.pixels - (top - box.top));
                await tester.pumpAndSettle();
                break;
              }
            }
            await audit('$where @$at');
            if (at >= position.maxScrollExtent) break;
          }
        }

        await open(tester);
        await tap(tester, find.byType(FilterChip));
        await auditAll('gün');
        await tester.drag(find.byType(ListView), const Offset(0, 9000));
        await tester.pumpAndSettle();
        await tester.scrollUntilVisible(
          find.textContaining('Muhammed'),
          200,
          scrollable: find.byType(Scrollable).first,
        );
        await tap(tester, find.textContaining('Muhammed'));
        await tester.scrollUntilVisible(
          find.byKey(const Key('complaint')),
          200,
          scrollable: find.byType(Scrollable).last,
        );
        await tap(tester, find.byKey(const Key('complaint')));
        await tester.scrollUntilVisible(
          find.byKey(const Key('notes')),
          200,
          scrollable: find.byType(Scrollable).last,
        );
        await tap(tester, find.byKey(const Key('notes')));
        await auditAll('ayrıntı');
        final actions = find.byKey(const Key('statusActions'));
        final buttons = find.descendant(
          of: actions,
          matching: find.bySubtype<ButtonStyleButton>(),
        );
        // Geldi, gelmedi, iptal; iptal penceresi gerekçe alanıyla.
        expect(buttons, findsNWidgets(3));
        await tap(tester, buttons.last);
        await audit('iptal penceresi');
        await tap(tester, find.text(lang == 'tr' ? 'Vazgeç' : 'Go back'));
        final detailHandler = server.handlers['$appointments/a1']!;
        server.handlers['$appointments/a1'] = offline;
        await tester.tap(find.byIcon(Icons.refresh).last);
        await tester.pumpAndSettle();
        await auditAll('ayrıntı çevrimdışı');
        server.handlers['$appointments/a1'] = detailHandler;
        await tester.tap(find.byType(BackButton));
        await tester.pumpAndSettle();
        await tester.drag(find.byType(ListView), const Offset(0, 9000));
        await tester.pumpAndSettle();
        await tap(tester, find.byIcon(Icons.pending_actions));
        await auditAll('onay bekleyenler');
        await tester.tap(find.byType(BackButton));
        await tester.pumpAndSettle();
        await tap(tester, find.text(lang == 'tr' ? 'Hafta' : 'Week'));
        await auditAll('hafta');
        server.handlers[appointments] = offline;
        await tester.tap(find.byIcon(Icons.refresh));
        await tester.pumpAndSettle();
        await auditAll('çevrimdışı');
        semantics.dispose();
      },
    );
  }
}

class _FakeLauncher extends UrlLauncherPlatform {
  final urls = <String>[];
  bool result = true;

  @override
  LinkDelegate? get linkDelegate => null;

  @override
  Future<bool> launchUrl(String url, LaunchOptions options) async {
    urls.add(url);
    return result;
  }
}
