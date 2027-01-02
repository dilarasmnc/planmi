enum StaffRole {
  superAdmin('SuperAdmin'),
  clinicAdmin('ClinicAdmin'),
  dentist('Dentist'),
  receptionist('Receptionist'),

  /// Sunucuya sonradan eklenen, bu sürümün bilmediği rol.
  unknown('');

  const StaffRole(this.apiName);
  final String apiName;

  static StaffRole parse(Object? value) => values.firstWhere(
    (r) => r != unknown && r.apiName == value,
    orElse: () => unknown,
  );

  /// Mobil uygulama yalnızca klinik personeli içindir.
  bool get supported => switch (this) {
    clinicAdmin || dentist || receptionist => true,
    superAdmin || unknown => false,
  };
}

class StaffUser {
  const StaffUser({
    required this.id,
    required this.fullName,
    required this.role,
    required this.clinicName,
  });

  factory StaffUser.fromJson(Map<String, dynamic> json) => StaffUser(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    role: StaffRole.parse(json['role']),
    clinicName: json['clinicName'] as String? ?? '',
  );

  final String id;
  final String fullName;
  final StaffRole role;
  final String clinicName;
}

class AuthResult {
  const AuthResult({
    required this.accessToken,
    required this.refreshToken,
    required this.user,
  });

  factory AuthResult.fromJson(Map<String, dynamic> json) => AuthResult(
    accessToken: json['accessToken'] as String,
    refreshToken: json['refreshToken'] as String,
    user: StaffUser.fromJson(json['user'] as Map<String, dynamic>),
  );

  final String accessToken;
  final String refreshToken;
  final StaffUser user;
}
