import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:planmi_staff/app.dart';

void main() {
  testWidgets('varsayılan dil telefondan bağımsız olarak Türkçedir', (
    tester,
  ) async {
    tester.platformDispatcher.localesTestValue = const [Locale('en', 'US')];
    addTearDown(tester.platformDispatcher.clearLocalesTestValue);
    await tester.pumpWidget(const PlanMiStaffApp());
    await tester.pumpAndSettle();
    expect(find.text('Uygulama kuruldu'), findsOneWidget);
  });

  testWidgets('İngilizce metinler gösterilir', (tester) async {
    await tester.pumpWidget(const PlanMiStaffApp(locale: Locale('en')));
    await tester.pumpAndSettle();
    expect(find.text('The app is installed'), findsOneWidget);
  });

  testWidgets('küçük ekran ve iki kat yazıda taşma yok, kontrast yeterli', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 480);
    tester.view.devicePixelRatio = 1;
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await tester.pumpWidget(const PlanMiStaffApp());
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    await expectLater(tester, meetsGuideline(textContrastGuideline));
  });
}
