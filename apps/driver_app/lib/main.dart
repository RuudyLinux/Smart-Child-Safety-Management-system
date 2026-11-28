import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'core/api_client.dart';
import 'core/session_store.dart';
import 'core/theme.dart';
import 'data/driver_api.dart';
import 'features/auth/sign_in_screen.dart';
import 'features/home/home_screen.dart';
import 'rfid/mock_rfid_reader.dart';
import 'rfid/nfc_rfid_reader.dart';
import 'state/app_state.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  final client = ApiClient();
  final app = AppState(client: client, api: HttpDriverApi(client), store: SecureSessionStore())..init();
  runApp(DriverApp(app: app, readers: RfidReaderFactory.forPlatform(nfc: NfcRfidReader())));
}

class DriverApp extends StatelessWidget {
  final AppState app;
  final RfidReaderFactory readers;
  const DriverApp({super.key, required this.app, required this.readers});

  @override
  Widget build(BuildContext context) => MultiProvider(
        providers: [
          ChangeNotifierProvider.value(value: app),
          Provider.value(value: readers),
        ],
        child: MaterialApp(
          title: 'ChildGuard Driver',
          debugShowCheckedModeBanner: false,
          theme: buildTheme(),
          themeMode: ThemeMode.light,
          home: Consumer<AppState>(
            builder: (_, s, _) => switch (s.status) {
              AuthStatus.loading => const Scaffold(body: Center(child: CircularProgressIndicator())),
              AuthStatus.signedIn => const HomeScreen(),
              _ => const SignInScreen(),
            },
          ),
        ),
      );
}
