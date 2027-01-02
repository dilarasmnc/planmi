import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../../api/error_text.dart';
import '../../auth/session.dart';
import '../../l10n/app_localizations.dart';
import '../../widgets/notice_box.dart';
import 'auth_scaffold.dart';

class LoginPage extends StatefulWidget {
  const LoginPage({super.key, required this.onLogin, required this.notice});

  final Future<void> Function(String email, String password) onLogin;
  final SignedOutNotice notice;

  @override
  State<LoginPage> createState() => _LoginPageState();
}

class _LoginPageState extends State<LoginPage> {
  final _email = TextEditingController();
  final _password = TextEditingController();
  Object? _error;
  bool _busy = false;
  bool _showPassword = false;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  bool get _canSubmit =>
      !_busy && _email.text.trim().isNotEmpty && _password.text.isNotEmpty;

  Future<void> _submit() async {
    if (!_canSubmit) return;
    FocusScope.of(context).unfocus();
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.onLogin(_email.text.trim(), _password.text);
      TextInput.finishAutofillContext();
      if (mounted) _password.clear();
    } catch (e) {
      if (mounted) setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final notice = switch (widget.notice) {
      SignedOutNotice.none => null,
      SignedOutNotice.expired => l10n.errorSessionExpired,
      SignedOutNotice.unsupportedRole => l10n.unsupportedRole,
      SignedOutNotice.notRevoked => l10n.signOutNotRevoked,
    };
    final error = _error;
    return AuthScaffold(
      children: [
        Semantics(
          header: true,
          child: Text(
            l10n.signInTitle,
            textAlign: TextAlign.center,
            style: Theme.of(context).textTheme.titleLarge,
          ),
        ),
        const SizedBox(height: 16),
        if (error != null)
          NoticeBox(errorText(l10n, error))
        else if (notice != null)
          NoticeBox(notice, kind: NoticeKind.info),
        const SizedBox(height: 16),
        AutofillGroup(
          child: Column(
            children: [
              TextField(
                key: const Key('email'),
                controller: _email,
                enabled: !_busy,
                keyboardType: TextInputType.emailAddress,
                textInputAction: TextInputAction.next,
                autocorrect: false,
                autofillHints: const [AutofillHints.username],
                decoration: InputDecoration(labelText: l10n.email),
                onChanged: (_) => setState(() {}),
              ),
              const SizedBox(height: 16),
              TextField(
                key: const Key('password'),
                controller: _password,
                enabled: !_busy,
                obscureText: !_showPassword,
                enableSuggestions: false,
                autocorrect: false,
                textInputAction: TextInputAction.done,
                autofillHints: const [AutofillHints.password],
                decoration: InputDecoration(
                  labelText: l10n.password,
                  suffixIcon: IconButton(
                    tooltip: _showPassword
                        ? l10n.hidePassword
                        : l10n.showPassword,
                    icon: Icon(
                      _showPassword ? Icons.visibility_off : Icons.visibility,
                    ),
                    onPressed: () =>
                        setState(() => _showPassword = !_showPassword),
                  ),
                ),
                onChanged: (_) => setState(() {}),
                onSubmitted: (_) => _submit(),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        FilledButton(
          key: const Key('signIn'),
          onPressed: _canSubmit ? _submit : null,
          child: Text(_busy ? l10n.loading : l10n.signIn),
        ),
        const SizedBox(height: 12),
        Text(l10n.forgotPasswordHelp, textAlign: TextAlign.center),
      ],
    );
  }
}
