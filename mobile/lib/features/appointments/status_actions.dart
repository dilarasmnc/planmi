import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../api/error_text.dart';
import '../../auth/providers.dart';
import '../../l10n/app_localizations.dart';
import '../../widgets/notice_box.dart';
import 'data.dart';
import 'models.dart';
import 'status_change.dart';
import 'widgets.dart';

const maxCancelReason = 500;

/// Durum düğmeleri ve son işlemin sonucu.
class StatusActions extends ConsumerStatefulWidget {
  const StatusActions({super.key, required this.detail});

  final AppointmentDetail detail;

  @override
  ConsumerState<StatusActions> createState() => _StatusActionsState();
}

class _StatusActionsState extends ConsumerState<StatusActions> {
  /// Hızlı çift dokunmada ikinci pencere açılmaz.
  bool _asking = false;

  Future<void> _change(AppointmentStatus status) async {
    final a = widget.detail.appointment;
    String? reason;
    if (status == AppointmentStatus.confirmed ||
        status == AppointmentStatus.cancelled) {
      if (_asking) return;
      _asking = true;
      final now = ref.read(nowProvider)();
      final answer = await showDialog<String>(
        context: context,
        // Çift dokunmanın ikincisi pencerenin dışına denk gelip onu kapatmasın.
        barrierDismissible: false,
        builder: (_) => _ConfirmDialog(
          cancelling: status == AppointmentStatus.cancelled,
          patientName: a.patientName,
          hasEmail: widget.detail.hasEmail,
          started: !a.start.isAfter(now),
        ),
      );
      _asking = false;
      if (answer == null || !mounted) return;
      reason = answer.isEmpty ? null : answer;
    }
    await ref
        .read(statusChangeProvider(a.id).notifier)
        .submit(a, status, reason: reason);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final detail = widget.detail;
    final a = detail.appointment;
    final change = ref.watch(statusChangeProvider(a.id));
    final data = ref.watch(detailProvider(a.id));
    final actions = allowedChanges(
      ref.watch(userProvider).role,
      a,
      ref.watch(nowProvider)(),
    );
    final offline = data.error?.isOffline ?? false;
    // Ekrandaki veri güncel değilken (bağlantı yok, hata, sonuç belirsiz) yazılmaz.
    final enabled = !change.locked && data.error == null && !data.loading;
    final status = statusText(l10n, a.status);

    final notice = switch (change.result) {
      null => null,
      ChangeResult.saved => NoticeBox(
        l10n.changeSaved(status),
        kind: NoticeKind.info,
      ),
      ChangeResult.stale => NoticeBox(
        l10n.changeStale(status),
        kind: NoticeKind.warning,
        icon: Icons.sync_problem,
      ),
      ChangeResult.lostThenRead => NoticeBox(
        l10n.changeLostThenRead(status),
        kind: NoticeKind.warning,
      ),
      // Sonradan yenilenince ekrandaki durum gerçektir; uyarı kalkar.
      ChangeResult.unknown =>
        data.error == null ? null : NoticeBox(l10n.changeUnknown),
      ChangeResult.rejected => NoticeBox(errorText(l10n, change.error!)),
    };
    if (notice == null && actions.isEmpty) return const SizedBox.shrink();

    Widget button(AppointmentStatus to) {
      final onPressed = enabled ? () => _change(to) : null;
      final (label, icon) = switch (to) {
        AppointmentStatus.confirmed => (l10n.actionConfirm, Icons.check),
        AppointmentStatus.completed => (l10n.actionComplete, Icons.how_to_reg),
        AppointmentStatus.noShow => (l10n.actionNoShow, Icons.person_off),
        _ => (l10n.actionCancel, Icons.close),
      };
      return to == AppointmentStatus.confirmed
          ? FilledButton.icon(
              onPressed: onPressed,
              icon: Icon(icon),
              label: Text(label),
            )
          : OutlinedButton.icon(
              style: OutlinedButton.styleFrom(
                minimumSize: const Size(48, 48),
                foregroundColor: to == AppointmentStatus.cancelled
                    ? AppointmentStatus.noShow.ink
                    : null,
              ),
              onPressed: onPressed,
              icon: Icon(icon),
              label: Text(label),
            );
    }

    final text = Theme.of(context).textTheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        ?notice,
        if (actions.isNotEmpty)
          Card(
            key: const Key('statusActions'),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  for (final to in actions) ...[
                    button(to),
                    const SizedBox(height: 8),
                  ],
                  if (change.saving)
                    Text(l10n.saving, textAlign: TextAlign.center)
                  else if (offline)
                    Text(l10n.offlineNoChanges, style: text.bodySmall)
                  else if (a.status == AppointmentStatus.confirmed &&
                      actions.contains(AppointmentStatus.completed) &&
                      detail.hasEmail)
                    Text(l10n.surveyHint, style: text.bodySmall),
                ],
              ),
            ),
          ),
        const SizedBox(height: 8),
      ],
    );
  }
}

/// Onaylama ve iptal hastaya e-posta gönderebildiği için önce sorulur. Vazgeçilirse null, onaylanırsa gerekçe (boş olabilir) döner.
class _ConfirmDialog extends StatefulWidget {
  const _ConfirmDialog({
    required this.cancelling,
    required this.patientName,
    required this.hasEmail,
    required this.started,
  });

  final bool cancelling;
  final String patientName;
  final bool hasEmail;

  /// Saati geçmiş randevu için sunucu onay/iptal e-postası göndermez.
  final bool started;

  @override
  State<_ConfirmDialog> createState() => _ConfirmDialogState();
}

class _ConfirmDialogState extends State<_ConfirmDialog> {
  final _reason = TextEditingController();

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final cancelling = widget.cancelling;
    return AlertDialog(
      scrollable: true,
      title: Text(
        cancelling ? l10n.confirmCancelTitle : l10n.confirmApproveTitle,
      ),
      content: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(widget.patientName),
          const SizedBox(height: 8),
          Text(
            !widget.hasEmail
                ? l10n.emailNotSentNoAddress
                : widget.started
                ? l10n.emailNotSentPast
                : l10n.emailWillBeSent,
            key: const Key('emailInfo'),
          ),
          if (cancelling) ...[
            const SizedBox(height: 16),
            TextField(
              key: const Key('cancelReason'),
              controller: _reason,
              minLines: 1,
              maxLines: 4,
              inputFormatters: [_MaxUnits()],
              decoration: InputDecoration(
                labelText: l10n.cancelReasonOptional,
                helperText: l10n.cancelReasonHelp,
                helperMaxLines: 4,
                counterText: '${_reason.text.length}/$maxCancelReason',
              ),
              onChanged: (_) => setState(() {}),
            ),
          ],
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: Text(l10n.back),
        ),
        FilledButton(
          key: const Key('confirmChange'),
          style: cancelling
              ? FilledButton.styleFrom(
                  backgroundColor: AppointmentStatus.noShow.ink,
                )
              : null,
          onPressed: () => Navigator.pop(context, _reason.text.trim()),
          child: Text(
            cancelling ? l10n.confirmCancelAction : l10n.actionConfirm,
          ),
        ),
      ],
    );
  }
}

/// Sunucuyla aynı ölçü (UTF-16 uzunluğu): Flutter'ın `maxLength`'i emojiyi tek karakter sayar, sunucu reddederdi.
class _MaxUnits extends TextInputFormatter {
  @override
  TextEditingValue formatEditUpdate(
    TextEditingValue oldValue,
    TextEditingValue newValue,
  ) {
    if (newValue.text.length <= maxCancelReason) return newValue;
    var text = '';
    for (final c in newValue.text.characters) {
      if (text.length + c.length > maxCancelReason) break;
      text += c;
    }
    return TextEditingValue(
      text: text,
      selection: TextSelection.collapsed(offset: text.length),
    );
  }
}
