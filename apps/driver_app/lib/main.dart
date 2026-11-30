import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'core/api_client.dart';
import 'core/layout.dart';
import 'core/session_store.dart';
import 'core/theme.dart';
import 'data/driver_api.dart';
import 'location/geolocator_location_source.dart';
import 'location/location_tracker.dart';
import 'features/auth/sign_in_screen.dart';
import 'features/shell/driver_shell.dart';
import 'rfid/mock_rfid_reader.dart';
import 'rfid/nfc_rfid_reader.dart';
import 'rfid/usb_wedge_rfid_reader.dart';
import 'state/app_state.dart';
import 'widgets/cg.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  final client = ApiClient();
  final api = HttpDriverApi(client);
  final tracker = LocationTracker(source: GeolocatorLocationSource(), upload: api.uploadLocations);
  final app = AppState(client: client, api: api, store: SecureSessionStore(), tracker: tracker)..init();
  runApp(DriverApp(app: app, readers: RfidReaderFactory.forPlatform(usb: UsbWedgeRfidReader(), nfc: NfcRfidReader())));
}

class DriverApp extends StatelessWidget {
  final AppState app;
  final RfidReaderFactory readers;
  const DriverApp({super.key, required this.app, required this.readers});

  @override
  Widget build(BuildContext context) => MultiProvider(
        providers: [
          ChangeNotifierProvider.value(value: app),
          if (app.tracker != null) ChangeNotifierProvider.value(value: app.tracker!),
          Provider.value(value: readers),
        ],
        child: MaterialApp(
          title: 'ChildGuard Driver',
          debugShowCheckedModeBanner: false,
          theme: buildTheme(),
          themeMode: ThemeMode.light,
          // A phone held sideways has little height: a shorter top bar leaves more room for the page.
          builder: (context, child) => CgLayout.isShort(context)
              ? Theme(
                  data: Theme.of(context).copyWith(appBarTheme: Theme.of(context).appBarTheme.copyWith(toolbarHeight: 48)),
                  child: child!,
                )
              : child!,
          home: Consumer<AppState>(
            builder: (_, s, _) => switch (s.status) {
              AuthStatus.loading => const Scaffold(
                  body: Center(
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      CgBrandMark(size: 52),
                      SizedBox(height: CgSpace.lg),
                      SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5)),
                    ]),
                  ),
                ),
              AuthStatus.signedIn => const DriverShell(),
              _ => const SignInScreen(),
            },
          ),
        ),
      );
}
