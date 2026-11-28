import 'package:flutter/material.dart';

/// Light, high-contrast theme for use in daylight at a bus door. Status colours always come with words or icons.
class CgColors {
  static const primary = Color(0xFF1F5FBF);
  static const background = Color(0xFFF5F7FB);
  static const surface = Colors.white;
  static const text = Color(0xFF14213D);
  static const textMuted = Color(0xFF5B6B86);
  static const border = Color(0xFFDCE3EE);
  static const success = Color(0xFF13804B);
  static const successSoft = Color(0xFFE5F5EC);
  static const warning = Color(0xFFA15C00);
  static const warningSoft = Color(0xFFFFF3E0);
  static const danger = Color(0xFFB3261E);
  static const dangerSoft = Color(0xFFFDECEA);
  static const info = Color(0xFF1F5FBF);
  static const infoSoft = Color(0xFFE8F0FC);
}

ThemeData buildTheme() {
  final scheme = ColorScheme.fromSeed(
    seedColor: CgColors.primary,
    brightness: Brightness.light,
    surface: CgColors.surface,
  );
  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    scaffoldBackgroundColor: CgColors.background,
    appBarTheme: const AppBarTheme(
      backgroundColor: CgColors.surface,
      foregroundColor: CgColors.text,
      elevation: 0,
      scrolledUnderElevation: 1,
      centerTitle: false,
    ),
    cardTheme: CardThemeData(
      color: CgColors.surface,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14), side: const BorderSide(color: CgColors.border)),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: CgColors.surface,
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(10)),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52), textStyle: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600)),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
    ),
    textTheme: const TextTheme(
      headlineSmall: TextStyle(fontWeight: FontWeight.w700, color: CgColors.text),
      titleMedium: TextStyle(fontWeight: FontWeight.w600, color: CgColors.text),
      bodyMedium: TextStyle(color: CgColors.text),
    ),
  );
}
