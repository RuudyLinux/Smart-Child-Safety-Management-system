/// The server's password rule (ChangePasswordRequestValidator / activation): 8+ characters, an uppercase letter and
/// a digit. Checked on the phone first so the driver sees the reason before anything is sent.
String? passwordRule(String? v) {
  if (v == null || v.length < 8) return 'At least 8 characters.';
  if (!RegExp('[A-Z]').hasMatch(v)) return 'Include an uppercase letter.';
  if (!RegExp('[0-9]').hasMatch(v)) return 'Include a digit.';
  return null;
}
