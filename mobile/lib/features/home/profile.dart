import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../api/api_error.dart';
import '../../auth/auth_models.dart';
import '../../auth/session.dart';

/// İkisi de `app.dart`'ta her oturum için yeniden verilir.
final sessionProvider = Provider<Session>((ref) => throw UnimplementedError());
final initialUserProvider = Provider<StaffUser>(
  (ref) => throw UnimplementedError(),
);

/// Telefonun saati; testte değiştirilir.
final nowProvider = Provider<DateTime Function()>((ref) => DateTime.now);

class ProfileState {
  const ProfileState(this.user, this.updatedAt, [this.error]);

  final StaffUser user;

  /// Ekrandaki verinin sunucudan son alındığı an.
  final DateTime updatedAt;
  final Object? error;
}

class ProfileNotifier extends Notifier<ProfileState> {
  @override
  ProfileState build() =>
      ProfileState(ref.watch(initialUserProvider), ref.watch(nowProvider)());

  /// Hata olursa eski veri ekranda kalır, yanında neden ve son güncelleme saati gösterilir.
  Future<void> refresh() async {
    try {
      final json = await ref
          .read(sessionProvider)
          .api
          .request('GET', '/api/v1/auth/me');
      if (!ref.mounted) return;
      state = ProfileState(
        StaffUser.fromJson(
          (json as Map<String, dynamic>)['user'] as Map<String, dynamic>,
        ),
        ref.read(nowProvider)(),
      );
    } on ApiError catch (e) {
      if (ref.mounted) state = ProfileState(state.user, state.updatedAt, e);
    } on TypeError {
      if (ref.mounted) {
        state = ProfileState(state.user, state.updatedAt, ApiError.unexpected);
      }
    }
  }
}

final profileProvider = NotifierProvider<ProfileNotifier, ProfileState>(
  ProfileNotifier.new,
);
