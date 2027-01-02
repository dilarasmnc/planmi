import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:timezone/timezone.dart' show LocationNotFoundException;

import '../auth/providers.dart';
import 'api_error.dart';

/// Sunucudan okunan verinin ekrandaki hâli. Yalnızca bellektedir, telefona yazılmaz.
@immutable
class Loaded<T> {
  const Loaded({this.value, this.updatedAt, this.error, this.loading = false});

  final T? value;

  /// [value]'nun sunucudan alındığı an.
  final DateTime? updatedAt;
  final ApiError? error;
  final bool loading;
}

/// Açılınca yükler, [refresh] ile yeniler. Bağlantı koparsa eski veri ekranda kalır; sunucu "yok" veya "yetkiniz yok" derse kalmaz.
abstract class LoadNotifier<T> extends Notifier<Loaded<T>> {
  Future<T> fetch();

  Future<void>? _running;

  /// Artınca süren okuma yok sayılır: kayıttan önce başlamış bir okuma, yeni durumun üstüne eskisini yazamaz.
  int _generation = 0;

  @override
  Loaded<T> build() {
    Future.microtask(() {
      if (ref.mounted) refresh();
    });
    return Loaded<T>(loading: true);
  }

  Future<void> refresh() {
    final running = _running;
    if (running != null) return running;
    late final Future<void> current;
    current = _load().whenComplete(() {
      if (identical(_running, current)) _running = null;
    });
    return _running = current;
  }

  /// Süren okumayı beklemeden yeniden okur (veri az önce değişti).
  Future<void> reload() {
    _generation++;
    _running = null;
    return refresh();
  }

  /// Sunucunun kayıt yanıtıyla gelen güncel değer.
  void put(T value) {
    _generation++;
    _running = null;
    state = Loaded(value: value, updatedAt: ref.read(nowProvider)());
  }

  Future<void> _load() async {
    final generation = _generation;
    state = Loaded(
      value: state.value,
      updatedAt: state.updatedAt,
      error: state.error,
      loading: true,
    );
    ApiError error;
    try {
      final value = await fetch();
      if (ref.mounted && generation == _generation) {
        state = Loaded(value: value, updatedAt: ref.read(nowProvider)());
      }
      return;
    } on ApiError catch (e) {
      error = e;
    } on TypeError {
      error = ApiError.unexpected;
    } on FormatException {
      error = ApiError.unexpected;
    } on LocationNotFoundException {
      error = ApiError.unexpected;
    }
    if (!ref.mounted || generation != _generation) return;
    final keep =
        error.status == 0 || error.status == 429 || error.status >= 500;
    state = Loaded(
      value: keep ? state.value : null,
      updatedAt: keep ? state.updatedAt : null,
      error: error,
    );
  }
}
