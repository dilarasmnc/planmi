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

  @override
  Loaded<T> build() {
    Future.microtask(() {
      if (ref.mounted) refresh();
    });
    return Loaded<T>(loading: true);
  }

  Future<void> refresh() =>
      _running ??= _load().whenComplete(() => _running = null);

  Future<void> _load() async {
    state = Loaded(
      value: state.value,
      updatedAt: state.updatedAt,
      error: state.error,
      loading: true,
    );
    ApiError error;
    try {
      final value = await fetch();
      if (ref.mounted) {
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
    if (!ref.mounted) return;
    final keep =
        error.status == 0 || error.status == 429 || error.status >= 500;
    state = Loaded(
      value: keep ? state.value : null,
      updatedAt: keep ? state.updatedAt : null,
      error: error,
    );
  }
}
