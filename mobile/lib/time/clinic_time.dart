import 'package:intl/intl.dart';
import 'package:timezone/data/latest_all.dart' as tz_data;
import 'package:timezone/timezone.dart' as tz;

bool _loaded = false;

/// Klinik saat dilimi. Ekrandaki her gün ve saat buradan geçer; telefonun saat dilimi hiçbir hesapta kullanılmaz.
///
/// Klinik günü, saati olmayan bir takvim günüdür ve `DateTime.utc(yıl, ay, gün)` olarak tutulur.
class ClinicTime {
  /// Bilinmeyen kimlikte hata verir: yanlış saat göstermek yerine ekran hata gösterir.
  ClinicTime(String timeZoneId) : _location = _find(timeZoneId);

  final tz.Location _location;

  static tz.Location _find(String id) {
    if (!_loaded) {
      tz_data.initializeTimeZones();
      _loaded = true;
    }
    return tz.getLocation(id);
  }

  DateTime dayOf(DateTime instant) {
    final t = tz.TZDateTime.from(instant, _location);
    return DateTime.utc(t.year, t.month, t.day);
  }

  /// Klinik gününün başladığı an (UTC). Yaz saati geçişinde gün 23 veya 25 saat sürebilir.
  DateTime startOfDay(DateTime day) => DateTime.fromMillisecondsSinceEpoch(
    tz.TZDateTime(
      _location,
      day.year,
      day.month,
      day.day,
    ).millisecondsSinceEpoch,
    isUtc: true,
  );

  /// 24 saat `SS:dd`, iki dilde aynı.
  String hhmm(DateTime instant) {
    final t = tz.TZDateTime.from(instant, _location);
    return '${_two(t.hour)}:${_two(t.minute)}';
  }

  String dateTime(DateTime instant, String lang) =>
      '${formatDate(dayOf(instant), lang)} ${hhmm(instant)}';
}

String _two(int n) => n.toString().padLeft(2, '0');

DateTime addDays(DateTime day, int n) =>
    DateTime.utc(day.year, day.month, day.day + n);

DateTime mondayOf(DateTime day) => addDays(day, 1 - day.weekday);

/// TR `GG.AA.YYYY`, EN `DD/MM/YYYY` (web ile aynı).
String formatDate(DateTime day, String lang) {
  final sep = lang == 'en' ? '/' : '.';
  return [_two(day.day), _two(day.month), '${day.year}'].join(sep);
}

/// "Pazartesi 04.01.2027" / "Monday 04/01/2027".
String formatDay(DateTime day, String lang) =>
    '${DateFormat.EEEE(lang).format(day)} ${formatDate(day, lang)}';
