using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Library.Commons.Game.Server.Entities.Hub.Events;

/// <summary>
/// What the game server sends players about 30 times a second, so it is built to be small: coordinates are one flat
/// list, plain values are left out, names are short where there are many of a thing. See SnapshotBuilder.
/// </summary>
public record SnapshotEvent
{
    [JsonPropertyName("room")]
    public SnapshotRoom Room { get; set; } = new();

    [JsonPropertyName("snakes")]
    public List<SnapshotSnake> Snakes { get; set; } = new();

    /// <summary>The foods on the map. Left out of the snapshots a player is sent while play goes on: they are sent as <see cref="FoodsEvent"/> when they change.</summary>
    [JsonPropertyName("foods")]
    public List<SnapshotFood>? Foods { get; set; } = new();

    [JsonPropertyName("shots")]
    public List<SnapshotShot> Shots { get; set; } = new();

    /// <summary>Spots about to be struck by lightning or a meteor. Left out while there are none.</summary>
    [JsonPropertyName("strikes")]
    public List<SnapshotStrike>? Strikes { get; set; }

    /// <summary>The boss standing in the room. Left out while there is none.</summary>
    [JsonPropertyName("boss")]
    public SnapshotBoss? Boss { get; set; }

    /// <summary>The vault standing in the room. Left out while there is none.</summary>
    [JsonPropertyName("vault")]
    public SnapshotVault? Vault { get; set; }

    /// <summary>The safe zone of the room. Left out while there is none.</summary>
    [JsonPropertyName("zone")]
    public SnapshotZone? Zone { get; set; }

    /// <summary>Mines lying on the map. Left out while there are none.</summary>
    [JsonPropertyName("mines")]
    public List<SnapshotMine>? Mines { get; set; }

    /// <summary>The snake that is wanted. Left out while none is.</summary>
    [JsonPropertyName("bounty")]
    public SnapshotBounty? Bounty { get; set; }

    /// <summary>Milliseconds left of the fruit shower that is going on. Left out while there is none.</summary>
    [JsonPropertyName("shower")]
    public int? Shower { get; set; }

    /// <summary>Milliseconds left of the sugar rush (boosting is free) that is going on. Left out while there is none.</summary>
    [JsonPropertyName("rush")]
    public int? Rush { get; set; }

    /// <summary>The maze that stands in the room. Left out while there is none.</summary>
    [JsonPropertyName("maze")]
    public SnapshotMaze? Maze { get; set; }

    /// <summary>
    /// The enemies of a survival room near the player's view (docs/SURVIVAL_MODE.md, section 6), four whole numbers each, in the order of
    /// their ids: the id less the id of the one before (the first: its id), x and y of its middle in world units, and one number with its
    /// kind (bits 0 to 2), its hit points left in 16 steps (bits 3 to 6), its heading in 16 steps clockwise from the right (bits 7 to 10)
    /// and whether it was hit just now (bit 11). Not every enemy is in every snapshot: those on the screen go in every second one by the
    /// parity of their id, those in the margin every fourth; a client keeps one until it has not been told of it for a while. Left out in
    /// any other room, and while none is near.
    /// </summary>
    [JsonPropertyName("en")]
    public List<int>? En { get; set; }

    /// <summary>
    /// The game time of the room the snapshot is of, in milliseconds: its ticks times the length of one. A client places the snapshot on
    /// its timeline by it, so one sent off the beat (when a snake dies) is not shown as a full step. Left out when it is not known.
    /// </summary>
    [JsonPropertyName("t"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? T { get; set; }

    /// <summary>The custom events going on (docs/CUSTOM_EVENTS.md). Left out while there are none, so a snapshot without them is as it always was.</summary>
    [JsonPropertyName("ev"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SnapshotCustomEvent>? Ev { get; set; }

    /// <summary>
    /// The heads of every living snake of the room for the minimap (docs/GAME_DESIGN.md), as whole numbers: first the number of columns of
    /// a grid laid over the room (the cell is the room's width over it, and square), then the cells the heads are in from the lowest
    /// up, each as its distance from the one before (the first from 0); a cell is <c>row * columns + column</c>. The same for everyone
    /// in the room and in no other way told apart: no name, no size, no kind. In about every fifteenth snapshot, not every one; a
    /// client keeps the last it heard. Left out in the others, and when no snake is alive, so a snapshot without it is as it always was.
    /// </summary>
    [JsonPropertyName("mm"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? Mm { get; set; }

    /// <summary>
    /// What the player's own snake has done in its present life, for its HUD (docs/GAME_DESIGN.md, the HUD). Only ever in the snapshot a
    /// player is sent for itself, never about another snake, so it cannot tell a bot from a person. Left out while all of it is zero.
    /// </summary>
    [JsonPropertyName("me"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SnapshotTally? Me { get; set; }

    /// <summary>
    /// Milliseconds until the player's own snake steps away (docs/GAME_DESIGN.md, 5d), for the countdown on its HUD. Only in the snapshot a player is sent
    /// for itself, and left out while it is not stepping away.
    /// </summary>
    [JsonPropertyName("aw"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Aw { get; set; }
}

/// <summary>
/// The tally of one life: kills, turrets brought down, vaults opened, prizes taken, bounties claimed. Each key is left out while it is
/// zero, so a life that has done one thing sends one key.
/// </summary>
public record SnapshotTally
{
    [JsonPropertyName("k"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Kills { get; set; }

    [JsonPropertyName("t"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Turrets { get; set; }

    [JsonPropertyName("v"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Vaults { get; set; }

    [JsonPropertyName("p"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Prizes { get; set; }

    [JsonPropertyName("b"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Bounties { get; set; }
}

/// <summary>
/// The foods a player is told of. A food seldom changes, so this goes out when the foods change instead of with every snapshot. It is
/// either every food (<see cref="Foods"/>), or what changed since the last one (<see cref="Add"/>, <see cref="Del"/>) for a client that
/// said it takes changes.
/// </summary>
public record FoodsEvent
{
    /// <summary>Every food the player is to show, in place of the ones it had. Left out of a message of changes.</summary>
    [JsonPropertyName("foods")]
    public List<SnapshotFood>? Foods { get; set; }

    /// <summary>The foods that appeared. Left out when none did.</summary>
    [JsonPropertyName("add")]
    public List<SnapshotFood>? Add { get; set; }

    /// <summary>Where the foods that went were: x, y of each, one after the other. Done before <see cref="Add"/>. Left out when none went.</summary>
    [JsonPropertyName("del")]
    public List<int>? Del { get; set; }
}

/// <summary>
/// A maze: what a client needs to build the same walls (the seed, the cells, the corridor, the twistiness and the block size, from the
/// corner at x, y) and the milliseconds it has left. The prize is in the list of foods.
/// </summary>
public record SnapshotMaze
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>Cells across.</summary>
    [JsonPropertyName("c")]
    public int C { get; set; }

    /// <summary>Cells down.</summary>
    [JsonPropertyName("r")]
    public int R { get; set; }

    /// <summary>Blocks across a corridor.</summary>
    [JsonPropertyName("k")]
    public int K { get; set; }

    /// <summary>Twistiness, 0 to 100.</summary>
    [JsonPropertyName("v")]
    public int V { get; set; }

    [JsonPropertyName("s")]
    public uint S { get; set; }

    /// <summary>World units a block measures on a side.</summary>
    [JsonPropertyName("u")]
    public int U { get; set; }

    /// <summary>Milliseconds the maze stands if nobody takes the prize.</summary>
    [JsonPropertyName("t")]
    public int T { get; set; }
}

/// <summary>A mine: the spot, how far its blast reaches, and the milliseconds until it is armed (0 once it is).</summary>
public record SnapshotMine
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("r")]
    public int R { get; set; }

    [JsonPropertyName("t")]
    public int T { get; set; }
}

/// <summary>The wanted snake (its guid in the list of snakes), the milliseconds the mark has left, and the mass the killer is paid.</summary>
public record SnapshotBounty
{
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    [JsonPropertyName("t")]
    public int T { get; set; }

    [JsonPropertyName("m")]
    public long M { get; set; }
}

/// <summary>The safe zone: the middle, how far it reaches now and at the end, the phase it is in and the milliseconds left in it.</summary>
public record SnapshotZone
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>How far from the middle the zone reaches now, in world units.</summary>
    [JsonPropertyName("r")]
    public int R { get; set; }

    /// <summary>How far it will reach when it has closed.</summary>
    [JsonPropertyName("f")]
    public int F { get; set; }

    /// <summary>0 warning (nobody harmed yet), 1 closing, 2 holding.</summary>
    [JsonPropertyName("p")]
    public int P { get; set; }

    /// <summary>Milliseconds until the phase gives way to the next.</summary>
    [JsonPropertyName("t")]
    public int T { get; set; }
}

/// <summary>A boss: where it stands, how big it is, how much of it is left, and where its arms point (for the picture).</summary>
public record SnapshotBoss
{
    /// <summary>Its shots have this as their owner.</summary>
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>Side of its square, in world units.</summary>
    [JsonPropertyName("s")]
    public int S { get; set; }

    /// <summary>Hit points left, in whole percents; at least 1 while it stands.</summary>
    [JsonPropertyName("hp")]
    public int Hp { get; set; }

    /// <summary>Where the first arm points, in whole degrees, 0 to the right and turning clockwise.</summary>
    [JsonPropertyName("a")]
    public int A { get; set; }

    /// <summary>Number of arms, evenly spread.</summary>
    [JsonPropertyName("n")]
    public int N { get; set; }
}

/// <summary>A vault: where it stands, how big it is, how much of it is left and how long it stays. Who damaged it and its pot stay on the server.</summary>
public record SnapshotVault
{
    /// <summary>The damage notices of shots on it have this as their target.</summary>
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>Side of its square, in world units.</summary>
    [JsonPropertyName("s")]
    public int S { get; set; }

    /// <summary>Hit points left, in whole percents; at least 1 while it stands.</summary>
    [JsonPropertyName("hp")]
    public int Hp { get; set; }

    /// <summary>Milliseconds until it goes if nobody opens it.</summary>
    [JsonPropertyName("t")]
    public int T { get; set; }
}

/// <summary>A warning of a strike (lightning, a meteor): the spot, how far it reaches, the milliseconds left, and what it is.</summary>
public record SnapshotStrike
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("r")]
    public int R { get; set; }

    [JsonPropertyName("t")]
    public int T { get; set; }

    /// <summary>What is coming: 0 lightning, 1 a meteor.</summary>
    [JsonPropertyName("k")]
    public int K { get; set; }

    /// <summary>The custom event that marked it (its <c>i</c>), for its colour; left out for a built-in storm.</summary>
    [JsonPropertyName("e"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? E { get; set; }
}

public record SnapshotRoom
{
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }
}

/// <summary>
/// A snake. What seldom changes of it (<c>id</c>, <c>name</c>, <c>color</c>, <c>direction</c>, <c>perks</c>, <c>pt</c>) is left out, all
/// of it together, of the snapshots of a client that said it keeps them (SetViewRequest.SnakeChanges): such a client is told them when
/// the snake comes into its snapshots and when one changes. A snake without <c>id</c> is one of those: the rest is as last told.
/// </summary>
public record SnapshotSnake
{
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    /// <summary>Connection id of the owner. Null: this snake comes without what seldom changes.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; } = string.Empty;

    [JsonPropertyName("dead"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Dead { get; set; }

    [JsonPropertyName("boost"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Boost { get; set; }

    [JsonPropertyName("autoFire"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoFire { get; set; }

    [JsonPropertyName("score")]
    public long Score { get; set; }

    [JsonPropertyName("foodsEaten"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FoodsEaten { get; set; }

    /// <summary>Fill colour, for example #aa5500.</summary>
    [JsonPropertyName("color")]
    public string? Color { get; set; } = string.Empty;

    [JsonPropertyName("direction")]
    public string? Direction { get; set; } = string.Empty;

    [JsonPropertyName("perks")]
    public List<string>? Perks { get; set; }

    /// <summary>The tier of each of <c>perks</c>, in the same order. Left out while every perk is at the first.</summary>
    [JsonPropertyName("pt")]
    public List<int>? PerkTiers { get; set; }

    /// <summary>The id of the skin the snake wears (docs/COSMETICS.md). Left out when it wears none. Among what seldom changes.</summary>
    [JsonPropertyName("skin"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Skin { get; set; }

    /// <summary>The id of the glow around the snake. Left out when it has none. Among what seldom changes.</summary>
    [JsonPropertyName("glow"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Glow { get; set; }

    /// <summary>The ids of what else the snake wears (eyes, a trail, a burst), separated by commas. Left out when none. Among what seldom changes.</summary>
    [JsonPropertyName("wears"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Wears { get; set; }

    /// <summary>Extra lives the snake can still be saved with. Left out while it has none.</summary>
    [JsonPropertyName("lives"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Lives { get; set; }

    /// <summary>Milliseconds left of the protection after a life saved the snake. Left out while it has none.</summary>
    [JsonPropertyName("prot"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Protected { get; set; }

    /// <summary>How wide the head and body are, in percent of a new snake's (173 is 1.73 times). Left out while the snake is as thin as a new one.</summary>
    [JsonPropertyName("w"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Width { get; set; }

    /// <summary>The cooldown perks of the snake. Left out while it has none.</summary>
    [JsonPropertyName("ab")]
    public List<SnapshotAbility>? Abilities { get; set; }

    /// <summary>The power-ups the snake has, each with the milliseconds it has left. Left out while it has none.</summary>
    [JsonPropertyName("pu"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SnapshotPowerUp>? PowerUps { get; set; }

    /// <summary>
    /// The body segments, tail first and the head last, in tenths of a unit: x0, y0 of the tail, then for each next segment how far it is
    /// from the one before (dx, dy). Steps are a few digits where coordinates are six, and a long snake is most of a snapshot.
    /// </summary>
    [JsonPropertyName("pd")]
    public List<int> Path { get; set; } = new();

    /// <summary>
    /// What killed this snake, when it just died. Left out for living snakes and for dead ones whose death was not a collision
    /// (shot, strike, zone, etc.). Only in the snapshot the dying player receives for itself.
    /// </summary>
    [JsonPropertyName("dr"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SnapshotDeathReport? DeathReport { get; set; }
}

/// <summary>
/// A snapshot of the collision that killed a snake: direction the victim was heading, mass and width of both snakes,
/// and the exact world positions of the head and the segment it hit. Sent once, in the snapshot the dying player receives
/// for itself, so the client can show what happened.
/// </summary>
public record SnapshotDeathReport
{
    /// <summary>The direction the victim's head was facing when it died (left, up, right, down, angular).</summary>
    [JsonPropertyName("dir")]
    public string Direction { get; set; } = string.Empty;

    /// <summary>Mass (score) of the victim at the moment of death.</summary>
    [JsonPropertyName("myMass")]
    public long MyMass { get; set; }

    /// <summary>Width scale of the victim at the moment of death (1.0 = new snake).</summary>
    [JsonPropertyName("myWidth")]
    public double MyWidth { get; set; }

    /// <summary>World position of the victim's head at the moment of death.</summary>
    [JsonPropertyName("myHead")]
    public SnapshotPoint MyHead { get; set; } = new();

    /// <summary>Mass (score) of the snake whose body (or head) was hit.</summary>
    [JsonPropertyName("theirMass")]
    public long TheirMass { get; set; }

    /// <summary>Width scale of the snake whose body (or head) was hit.</summary>
    [JsonPropertyName("theirWidth")]
    public double TheirWidth { get; set; }

    /// <summary>World position of the segment that was hit.</summary>
    [JsonPropertyName("theirSeg")]
    public SnapshotPoint TheirSegment { get; set; } = new();

    /// <summary>Whether the segment hit was the other snake's head.</summary>
    [JsonPropertyName("headHit"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HeadHit { get; set; }
}

/// <summary>A point in world units, rounded to tenths.</summary>
public record SnapshotPoint
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }
}

/// <summary>A cooldown perk: its perk id, the milliseconds until it can be used again (0 when ready) and until its effect ends (0 when off).</summary>
public record SnapshotAbility
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("r"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Ready { get; set; }

    [JsonPropertyName("a"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Active { get; set; }
}

/// <summary>A power-up a reward gave a snake: its effect, by name (docs/PERKS.md, Power-ups), and the milliseconds until it wears off.</summary>
public record SnapshotPowerUp
{
    [JsonPropertyName("e")]
    public string Effect { get; set; } = string.Empty;

    [JsonPropertyName("t")]
    public int Left { get; set; }
}

public record SnapshotFood
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    /// <summary>Mass it gives; left out when it is 1.</summary>
    [JsonPropertyName("v")]
    public long? Value { get; set; }

    /// <summary>1 for the prize; left out for ordinary food.</summary>
    [JsonPropertyName("k")]
    public int? Kind { get; set; }

    [JsonPropertyName("c")]
    public string Color { get; set; } = string.Empty;
}

public record SnapshotShot
{
    [JsonPropertyName("guid")]
    public Guid Guid { get; set; }

    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    /// <summary>Guid of the snake that shot it.</summary>
    [JsonPropertyName("owner")]
    public Guid Owner { get; set; }
}
