import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'auth_models.dart';
import 'session.dart';

/// İkisi de `app.dart`'ta her oturum için yeniden verilir.
final sessionProvider = Provider<Session>((ref) => throw UnimplementedError());
final userProvider = Provider<StaffUser>((ref) => throw UnimplementedError());

/// Şimdiki an; testte değiştirilir.
final nowProvider = Provider<DateTime Function()>((ref) => DateTime.now);
