import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

Map<String, dynamic> _messages(String lang) {
  final json = jsonDecode(File('lib/l10n/app_$lang.arb').readAsStringSync());
  return (json as Map<String, dynamic>)
    ..removeWhere((key, _) => key.startsWith('@'));
}

void main() {
  test('TR ve EN metin anahtarları aynı, boş metin yok', () {
    final tr = _messages('tr');
    final en = _messages('en');
    expect(en.keys.toSet(), tr.keys.toSet());
    expect([...tr.values, ...en.values].where((v) => '$v'.trim().isEmpty), []);
  });
}
