import 'package:material_ui/material_ui.dart';

import '../../theme/app_theme.dart';
import '../../widgets/language_switch.dart';

/// Oturum dışı ekranların ortak çerçevesi: logo, içerik, dil seçimi.
class AuthScaffold extends StatelessWidget {
  const AuthScaffold({super.key, required this.children});

  final List<Widget> children;

  @override
  Widget build(BuildContext context) => Scaffold(
    body: SafeArea(
      child: Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 420),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  'PlanMi',
                  textAlign: TextAlign.center,
                  style: Theme.of(context).textTheme.headlineLarge?.copyWith(
                    color: AppColors.cta,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: 16),
                ...children,
                const SizedBox(height: 24),
                const Center(child: LanguageSwitch()),
              ],
            ),
          ),
        ),
      ),
    ),
  );
}
