using System;
using DirectCoop;

var gate = new RoomGate(7, "Room", true, 10);
Require(RoomGate.IsWaitingForPlayer(LoadStage.Loading) && RoomGate.IsWaitingForPlayer(LoadStage.Revealing), "Slow clients can be removed");
Require(!RoomGate.IsWaitingForPlayer(LoadStage.SceneReady) && !RoomGate.IsWaitingForPlayer(LoadStage.Ready), "Do not remove guests waiting for the host or another player");
for (int i = 0; i < 4; i++) gate.Add(i, $"P{i}");
for (int i = 0; i < 3; i++) Reveal(gate, i);
Require(!gate.Complete, "Three of four cannot release the room");
Require(!gate.Advance(3, 7, LoadStage.Ready, 55), "Timeout cannot bypass the reveal");
Require(gate.Members[3].Since == 10, "Elapsed time starts at transition");
Require(!gate.Advance(3, 6, LoadStage.SceneReady, 56), "Ignore stale scene acknowledgements");
Require(!gate.Advance(9, 7, LoadStage.SceneReady, 56), "Ignore nonparticipants");
Reveal(gate, 3);
Require(gate.Complete, "Release only when all four are ready");
Require(!gate.Advance(2, 7, LoadStage.Ready, 60), "Ignore duplicate ready");

var next = new RoomGate(8, "Room", true, 70);
next.Add(0, "host");
next.Add(3, "guest");
Require(!next.Advance(3, 7, LoadStage.Ready, 71), "Same scene name in another generation");
Reveal(next, 0);
Require(!next.Complete, "Hold even after arbitrary elapsed time");
next.Members.Remove(3);
Require(next.Complete, "Disconnected guest no longer blocks host");

var bootstrap = new RoomGate(9, "PlayGame", false, 0);
bootstrap.Add(0, "host");
Require(!bootstrap.Advance(0, 9, LoadStage.Ready, 10), "Bootstrap needs Mirror readiness");
Require(bootstrap.Advance(0, 9, LoadStage.SceneReady, 10), "Bootstrap scene loaded");
Require(bootstrap.Advance(0, 9, LoadStage.Ready, 10), "Bootstrap can release before heroes spawn");
Require(bootstrap.Complete, "Bootstrap release");
Console.WriteLine("PASS: four players, slow guest, duplicate/stale ACK, disconnect, bootstrap.");

var limbo = new RoomGate(10, "Limbo", true, 0);
for (int id = 0; id < 2; id++)
{
    limbo.Add(id, "player");
    Require(limbo.Advance(id, 10, LoadStage.SceneReady, 1), "Scene ready under loading screen");
    Require(limbo.Advance(id, 10, LoadStage.Decorating, 2), "Start Limbo decorations");
    Require(!limbo.Advance(id, 10, LoadStage.Revealing, 3), "Do not reveal undecorated terrain");
    Require(!limbo.Advance(id, 9, LoadStage.Decorated, 3), "Ignore previous room's decorations");
    Require(limbo.Advance(id, 10, LoadStage.Decorated, 4), "Decorations finished locally");
    Require(!limbo.Advance(id, 10, LoadStage.Ready, 4), "Decorations alone do not release combat");
}
Require(RoomGate.IsWaitingForPlayer(LoadStage.Decorating) && !RoomGate.IsWaitingForPlayer(LoadStage.Decorated), "Identify which player is still decorating");
for (int id = 0; id < 2; id++)
{
    Require(limbo.Advance(id, 10, LoadStage.Revealing, 5), "Reveal after decoration");
    Require(limbo.Advance(id, 10, LoadStage.Ready, 6), "Confirm visible room");
}
Require(limbo.Complete, "Release decorated room after both players can play");

var buffers = new ReceiveBuffers(4);
var firstPoll = buffers.ForPoll(10, 256);
firstPoll[0] = (IntPtr)123;
for (int i = 1; i <= 5; i++)
    buffers.ForPoll(10, 256)[0] = (IntPtr)i;
Require(firstPoll[0] == (IntPtr)123, "A second poll must not overwrite an in-flight receive");
Require(ReferenceEquals(firstPoll, buffers.ForPoll(11, 256)), "Reuse the arrays on the next frame");
Require(buffers.ForPoll(11, 12).Length == 12, "Steam requires the exact requested length");
MeasurePollAllocations(buffers, 12, 2);
Require(MeasurePollAllocations(buffers, 14, 10000) == 0, "No receive buffer allocations after warm-up");
Console.WriteLine("PASS: 40,000 receive polls with zero managed bytes allocated for their buffers.");

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining |
    System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
static long MeasurePollAllocations(ReceiveBuffers buffers, int firstFrame, int frameCount)
{
    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int frame = firstFrame; frame < firstFrame + frameCount; frame++)
        for (int peer = 0; peer < 4; peer++) buffers.ForPoll(frame, 256);
    return GC.GetAllocatedBytesForCurrentThread() - before;
}

static void Reveal(RoomGate gate, int id)
{
    Require(gate.Advance(id, gate.Generation, LoadStage.SceneReady, 100), "Scene ready");
    Require(!gate.Advance(id, gate.Generation, LoadStage.Ready, 101), "No visibility before reveal");
    Require(gate.Advance(id, gate.Generation, LoadStage.Revealing, 102), "Reveal requested");
    Require(gate.Advance(id, gate.Generation, LoadStage.Ready, 104), "Visibility confirmed");
}

static void Require(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}
