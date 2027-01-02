import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:planmi_staff/features/appointments/models.dart';
import 'package:planmi_staff/time/clinic_time.dart';
import 'package:timezone/timezone.dart' show LocationNotFoundException;

void main() {
  setUpAll(initializeDateFormatting);

  final istanbul = ClinicTime('Europe/Istanbul');

  test('saat klinik saat dilimindedir, telefonunki ne olursa olsun', () {
    final instant = DateTime.utc(2027, 1, 4, 21, 30);
    expect(istanbul.hhmm(instant), '00:30');
    expect(istanbul.dayOf(instant), DateTime.utc(2027, 1, 5));
    expect(ClinicTime('America/New_York').hhmm(instant), '16:30');
    expect(ClinicTime('Asia/Tokyo').hhmm(instant), '06:30');
    // Aynı an telefonun yerel saatiyle verilse de sonuç değişmez.
    expect(istanbul.hhmm(instant.toLocal()), '00:30');
  });

  test('klinik gününün başı; yaz saati geçişinde gün 23 ve 25 saattir', () {
    expect(
      istanbul.startOfDay(DateTime.utc(2027, 1, 5)).toIso8601String(),
      '2027-01-04T21:00:00.000Z',
    );
    final berlin = ClinicTime('Europe/Berlin');
    Duration length(DateTime d) =>
        berlin.startOfDay(addDays(d, 1)).difference(berlin.startOfDay(d));
    expect(length(DateTime.utc(2027, 3, 28)), const Duration(hours: 23));
    expect(length(DateTime.utc(2027, 10, 31)), const Duration(hours: 25));
  });

  test('bilinmeyen saat dilimi sessizce yanlış saat göstermez', () {
    expect(
      () => ClinicTime('Yok/Boyle'),
      throwsA(isA<LocationNotFoundException>()),
    );
  });

  test('hafta pazartesiden başlar, ay ve yıl geçişi doğru', () {
    expect(mondayOf(DateTime.utc(2027, 1, 3)), DateTime.utc(2026, 12, 28));
    expect(mondayOf(DateTime.utc(2027, 1, 4)), DateTime.utc(2027, 1, 4));
    expect(addDays(DateTime.utc(2026, 12, 28), 7), DateTime.utc(2027, 1, 4));
  });

  test('tarih biçimi', () {
    final day = DateTime.utc(2027, 1, 4);
    expect(formatDay(day, 'tr'), 'Pazartesi 04.01.2027');
    expect(formatDay(day, 'en'), 'Monday 04/01/2027');
  });

  test('saat dilimi yazmayan API metni UTC okunur', () {
    final expected = DateTime.utc(2027, 1, 4, 6);
    expect(parseInstant('2027-01-04T06:00:00'), expected);
    expect(parseInstant('2027-01-04T06:00:00Z'), expected);
    expect(parseInstant('2027-01-04T09:00:00+03:00'), expected);
  });

  test('uygulama kodu telefonun saat dilimine çevirmez', () {
    final offenders = [
      for (final f in Directory(
        'lib',
      ).listSync(recursive: true).whereType<File>())
        if (f.path.endsWith('.dart') &&
            !f.path.contains('l10n') &&
            RegExp(r'toLocal\(|TimeOfDay|timeZoneOffset|DateTime\.now\(')
                .hasMatch(f.readAsStringSync()))
          f.path,
    ];
    expect(offenders, isEmpty);
  });
}
