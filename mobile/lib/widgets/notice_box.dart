import 'package:material_ui/material_ui.dart';

import '../theme/app_theme.dart';

enum NoticeKind { error, info, warning }

/// Hata, bilgi ve uyarı kutusu. Ekran okuyucu, kutu görününce metni okur.
class NoticeBox extends StatelessWidget {
  const NoticeBox(
    this.text, {
    super.key,
    this.kind = NoticeKind.error,
    this.icon,
  });

  final String text;
  final NoticeKind kind;
  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    final (background, defaultIcon) = switch (kind) {
      NoticeKind.error => (const Color(0xFFFDE7E7), Icons.error_outline),
      NoticeKind.info => (Colors.white, Icons.info_outline),
      NoticeKind.warning => (AppColors.secondary, Icons.cloud_off_outlined),
    };
    return Semantics(
      liveRegion: true,
      container: true,
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: background,
          borderRadius: BorderRadius.circular(10),
        ),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(icon ?? defaultIcon, size: 20, color: AppColors.text),
            const SizedBox(width: 10),
            Expanded(
              child: Text(text, style: const TextStyle(color: AppColors.text)),
            ),
          ],
        ),
      ),
    );
  }
}
