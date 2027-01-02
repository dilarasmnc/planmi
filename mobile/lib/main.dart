import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';

import 'api/api_client.dart';
import 'api/base_url.dart';
import 'app.dart';
import 'auth/device_store.dart';
import 'auth/session.dart';

const _apiBaseUrl = String.fromEnvironment(
  'API_BASE_URL',
  defaultValue: 'http://localhost:5080',
);

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  const store = SecureDeviceStore();
  final api = ApiClient(
    baseUrl: parseBaseUrl(_apiBaseUrl, release: kReleaseMode),
    store: store,
  );
  runApp(
    PlanMiStaffApp(
      session: Session(api),
      store: store,
      language: await store.readLanguage(),
    ),
  );
}
