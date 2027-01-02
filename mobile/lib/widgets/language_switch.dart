import 'package:material_ui/material_ui.dart';

import '../l10n/app_localizations.dart';

/// Dil seçimini ekranlara taşır.
class LanguageScope extends InheritedWidget {
  const LanguageScope({super.key, required this.change, required super.child});

  final ValueChanged<String> change;

  @override
  bool updateShouldNotify(LanguageScope oldWidget) => false;
}

class LanguageSwitch extends StatelessWidget {
  const LanguageSwitch({super.key});

  @override
  Widget build(BuildContext context) => Semantics(
    container: true,
    label: AppLocalizations.of(context).language,
    child: SegmentedButton<String>(
      showSelectedIcon: false,
      segments: const [
        ButtonSegment(value: 'tr', label: Text('Türkçe')),
        ButtonSegment(value: 'en', label: Text('English')),
      ],
      selected: {Localizations.localeOf(context).languageCode},
      onSelectionChanged: (s) => context
          .getInheritedWidgetOfExactType<LanguageScope>()
          ?.change(s.first),
    ),
  );
}
