import 'package:material_ui/material_ui.dart';

/// Web ile aynı renkler (`frontend/src/theme`).
abstract final class AppColors {
  static const primary = Color(0xFF8C7CF0);
  static const background = Color(0xFFF5F3FE);
  static const cta = Color(0xFF5B4FD1);
  static const secondary = Color(0xFFFFD9C2);
  static const text = Color(0xFF2A2A38);
}

ThemeData buildAppTheme() => ThemeData(
  // Ana renk beyaz metinle yeterli kontrast sağlamaz; düğme ve çubuklarda CTA rengi kullanılır.
  colorScheme: ColorScheme.fromSeed(seedColor: AppColors.cta).copyWith(
    primary: AppColors.cta,
    onPrimary: Colors.white,
    secondary: AppColors.secondary,
    onSecondary: AppColors.text,
    onSurface: AppColors.text,
  ),
  scaffoldBackgroundColor: AppColors.background,
  appBarTheme: const AppBarTheme(
    backgroundColor: AppColors.cta,
    foregroundColor: Colors.white,
  ),
  inputDecorationTheme: const InputDecorationTheme(
    filled: true,
    fillColor: Colors.white,
    border: OutlineInputBorder(),
  ),
  cardTheme: const CardThemeData(color: Colors.white),
  filledButtonTheme: FilledButtonThemeData(
    style: FilledButton.styleFrom(minimumSize: const Size(48, 48)),
  ),
);
