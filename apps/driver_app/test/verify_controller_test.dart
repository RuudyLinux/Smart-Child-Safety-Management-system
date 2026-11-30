import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/verify/verify_controller.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fake_api.dart';

void main() {
  late FakeDriverApi api;
  late VerifyController c;
  final frames = List.generate(8, (i) => LiveFrame('f$i', i * 400));

  setUp(() {
    api = FakeDriverApi();
    c = VerifyController(api, tripId: 1);
  });

  test('school stop: card accepted by the server is the final success', () async {
    api.scanAnswers.add(handover(HandoverState.authorized, event: 'SchoolArrival'));
    await c.submitCard('AA11', 33);
    expect(c.stage, VerifyStage.authorized);
    expect(c.showSuccess, isTrue);
  });

  test('home stop: card accepted is NOT success; the guardian face is still required', () async {
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    await c.submitCard('AA11', 31);
    expect(c.stage, VerifyStage.awaitingFace);
    expect(c.showSuccess, isFalse);
  });

  test('refused card shows the server reason and never success', () async {
    api.scanAnswers.add(handover(HandoverState.rejected, code: 'CARD_REVOKED', message: 'This card is marked Lost and cannot be used.'));
    await c.submitCard('AA11', 31);
    expect(c.stage, VerifyStage.rejected);
    expect(c.handover!.message, contains('Lost'));
    expect(c.showSuccess, isFalse);
  });

  test('face pass recorded by the server is success, with the guardian', () async {
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    api.challengeAnswers.add(challenge());
    api.liveAnswers.add(FaceAttempt(handover(HandoverState.authorized, event: 'BusBoarding', face: true, guardianId: 1, guardianName: 'Priya'), face(verified: true)));
    await c.submitCard('AA11', 31);
    await c.beginFace();
    expect(c.stage, VerifyStage.capturingFace);
    await c.submitFace(frames);
    expect(c.stage, VerifyStage.authorized);
    expect(c.handover!.guardianName, 'Priya');
  });

  test('a verified face whose checkpoint the server then refused is a refusal, never a success', () async {
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    api.challengeAnswers.add(challenge());
    api.liveAnswers.add(FaceAttempt(handover(HandoverState.rejected, code: 'CARD_REVOKED', message: 'Card lost'), face(verified: true)));
    await c.submitCard('AA11', 31);
    await c.beginFace();
    await c.submitFace(frames);
    expect(c.stage, VerifyStage.rejected);
    expect(c.showSuccess, isFalse);
  });

  test('failed face with attempts left goes back to the face step with the reason', () async {
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    api.challengeAnswers.add(challenge());
    api.liveAnswers.add(FaceAttempt(handover(HandoverState.awaitingFace, face: true, attempts: 4), face(verified: false, message: 'Not recognised')));
    await c.submitCard('AA11', 31);
    await c.beginFace();
    await c.submitFace(frames);
    expect(c.stage, VerifyStage.awaitingFace);
    expect(c.lastFace!.message, 'Not recognised');
    expect(c.handover!.faceAttemptsLeft, 4);
  });

  test('no connection while checking a card: error, and retry resends the same scan id', () async {
    api.scanAnswers.addAll([offline(), handover(HandoverState.authorized, event: 'SchoolArrival')]);
    await c.submitCard('AA11', 33);
    expect(c.stage, VerifyStage.error);
    expect(c.showSuccess, isFalse);
    await c.retry();
    expect(c.stage, VerifyStage.authorized);
    expect(api.scans[0].scanId, api.scans[1].scanId);
  });

  test('no connection during the face check: error, never success, face step can be retried', () async {
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    api.challengeAnswers.addAll([challenge(), challenge()]);
    api.liveAnswers.add(offline());
    await c.submitCard('AA11', 31);
    await c.beginFace();
    await c.submitFace(frames);
    expect(c.stage, VerifyStage.error);
    await c.retry();
    expect(c.stage, VerifyStage.capturingFace); // a fresh challenge: the old token may already be spent
  });

  test('reset clears everything for the next student', () async {
    api.scanAnswers.add(handover(HandoverState.authorized, event: 'SchoolArrival'));
    await c.submitCard('AA11', 33);
    c.reset();
    expect(c.stage, VerifyStage.ready);
    expect(c.handover, isNull);
  });
}
