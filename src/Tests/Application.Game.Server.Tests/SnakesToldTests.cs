using System.Text.Json;
using Application.Game.Server.Services;
using Library.Commons.Game.Server.Entities.Hub.Events;

namespace Application.Game.Server.Tests;

/// <summary>
/// What seldom changes of a snake goes to a connection when the snake is new to it or one of those changes (<see cref="SnakesTold"/>).
/// Whatever happens, a client that keeps what it heard must end with every snake as the server has it.
/// </summary>
public sealed class SnakesToldTests
{
    private const string Connection = "c1";

    private readonly SnakesTold _told = new();

    private static SnapshotSnake Snake(Guid guid, string name = "Ana", string color = "#aa5500", string direction = "angular",
        List<string>? perks = null, List<int>? tiers = null, long score = 0)
        => new()
        {
            Guid = guid, Id = "connection-" + name, Name = name, Color = color, Direction = direction, Perks = perks, PerkTiers = tiers,
            Score = score, Path = [10, 20, 5, 0],
        };

    private List<SnapshotSnake> For(params SnapshotSnake[] snakes) => _told.For(Connection, [.. snakes], new Dictionary<Guid, SnapshotSnake>(), owned: true);

    [Fact]
    public void ASnakeNewToTheConnection_IsToldInFull()
    {
        var snake = Snake(Guid.NewGuid());

        Assert.Same(snake, For(snake).Single());
    }

    [Fact]
    public void ASnakeAlreadyTold_ComesWithoutWhatSeldomChanges_AndWithTheRest()
    {
        var guid = Guid.NewGuid();
        For(Snake(guid, perks: ["magnet"], tiers: [2]));

        var next = For(Snake(guid, perks: ["magnet"], tiers: [2], score: 7)).Single();

        Assert.True(SnakesTold.IsLean(next));
        Assert.Equal((null, null, null, null, null, null), (next.Id, next.Name, next.Color, next.Direction, next.Perks, next.PerkTiers));
        Assert.Equal((guid, 7L, 4), (next.Guid, next.Score, next.Path.Count));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("color")]
    [InlineData("direction")]
    [InlineData("id")]
    [InlineData("perks")]
    [InlineData("tiers")]
    public void ASnakeThatChangedInWhatSeldomChanges_IsToldInFullAgain(string what)
    {
        var guid = Guid.NewGuid();
        For(Snake(guid, perks: ["magnet"], tiers: [1]));
        var changed = what switch
        {
            "name" => Snake(guid, name: "Bia", perks: ["magnet"], tiers: [1]) with { Id = "connection-Ana" },
            "color" => Snake(guid, color: "#000000", perks: ["magnet"], tiers: [1]),
            "direction" => Snake(guid, direction: "left", perks: ["magnet"], tiers: [1]),
            "id" => Snake(guid, perks: ["magnet"], tiers: [1]) with { Id = "another" },
            "perks" => Snake(guid, perks: ["magnet", "armor"], tiers: [1]),
            _ => Snake(guid, perks: ["magnet"], tiers: [3]),
        };

        Assert.Same(changed, For(changed).Single());
        Assert.True(SnakesTold.IsLean(For(changed with { Score = 1 }).Single()));
    }

    [Fact]
    public void ASnakeThatLeftTheSnapshots_IsToldInFullWhenItComesBack()
    {
        var stays = Snake(Guid.NewGuid());
        var leaves = Snake(Guid.NewGuid(), name: "Bia");
        For(stays, leaves);
        For(stays);

        var back = For(stays, leaves);

        Assert.True(SnakesTold.IsLean(back[0]));
        Assert.Same(leaves, back[1]);
    }

    [Fact]
    public void EverySoOften_EverySnakeIsToldInFull()
    {
        var snake = Snake(Guid.NewGuid());
        var full = 0;
        for (var round = 1; round < SnakesTold.FullEvery * 2; round++)
            if (!SnakesTold.IsLean(For(snake).Single())) full++;

        // The first, because the snake is new, and the one that is number FullEvery.
        Assert.Equal(2, full);
    }

    [Fact]
    public void AForgottenConnection_IsToldInFullAgain()
    {
        var snake = Snake(Guid.NewGuid());
        For(snake);

        _told.Forget(Connection);

        Assert.Same(snake, For(snake).Single());
    }

    [Fact]
    public void EachConnection_IsToldByWhatItHeard()
    {
        var snake = Snake(Guid.NewGuid());
        For(snake);

        var other = _told.For("c2", [snake], new Dictionary<Guid, SnapshotSnake>(), owned: true).Single();

        Assert.Same(snake, other);
    }

    [Fact]
    public void ASharedList_IsNotChanged_AndTheLeanSnakeIsMadeOnceForAll()
    {
        var snake = Snake(Guid.NewGuid());
        var shared = new List<SnapshotSnake> { snake };
        var lean = new Dictionary<Guid, SnapshotSnake>();
        _told.For("c1", shared, lean, owned: false);
        _told.For("c2", shared, lean, owned: false);

        var first = _told.For("c1", shared, lean, owned: false);
        var second = _told.For("c2", shared, lean, owned: false);

        Assert.Same(snake, shared.Single());
        Assert.True(SnakesTold.IsLean(first.Single()));
        Assert.Same(first.Single(), second.Single());
    }

    [Fact]
    public void ALeanSnake_KeepsItsPowerUpsAndCooldowns_WhichChangeWithEverySnapshot()
    {
        var snake = Snake(Guid.NewGuid()) with
        {
            PowerUps = [new SnapshotPowerUp { Effect = "Magnet", Left = 4000 }], Abilities = [new SnapshotAbility { Id = "dash", Ready = 900 }]
        };

        var lean = SnakesTold.Lean(snake);

        Assert.Same(snake.PowerUps, lean.PowerUps);
        Assert.Same(snake.Abilities, lean.Abilities);
    }

    [Fact]
    public void ALeanSnake_IsWrittenWithoutWhatSeldomChanges()
    {
        var guid = Guid.NewGuid();
        var json = JsonSerializer.Serialize(SnakesTold.Lean(Snake(guid, perks: ["magnet"], tiers: [2], score: 3)), GameJsonOptions.Create());

        Assert.Equal($$"""{"guid":"{{guid}}","score":3,"pd":[10,20,5,0]}""", json);
    }

    [Fact]
    public void Merged_KeepsWhatTheSnapshotThatIsSkippedSaidOfASnake()
    {
        var guid = Guid.NewGuid();
        var gone = Guid.NewGuid();
        var waiting = new SnapshotEvent { Snakes = For(Snake(guid, perks: ["magnet"]), Snake(gone, name: "Bia")) };
        var next = new SnapshotEvent { Snakes = For(Snake(guid, perks: ["magnet"], score: 9)) };
        Assert.True(SnakesTold.IsLean(next.Snakes.Single()));

        var merged = SnakesTold.Merged(waiting, next);

        var snake = merged.Snakes.Single();
        Assert.Equal(("connection-Ana", "Ana", "#aa5500", "angular", 9L), (snake.Id, snake.Name, snake.Color, snake.Direction, snake.Score));
        Assert.Equal(["magnet"], snake.Perks);
    }

    [Fact]
    public void Merged_LeavesAloneWhatTheNewerSays()
    {
        var guid = Guid.NewGuid();
        var waiting = new SnapshotEvent { Snakes = For(Snake(guid)) };
        var renamed = Snake(guid, name: "Bia");
        var next = new SnapshotEvent { Snakes = For(renamed) };

        Assert.Same(renamed, SnakesTold.Merged(waiting, next).Snakes.Single());
    }

    /// <summary>What a client does with the snakes of a snapshot: keeps what a full one says, fills a lean one from what it kept.</summary>
    private sealed class Client
    {
        private Dictionary<Guid, SnapshotSnake> _kept = new();

        public List<SnapshotSnake> Take(SnapshotEvent snapshot)
        {
            var kept = new Dictionary<Guid, SnapshotSnake>();
            var shown = new List<SnapshotSnake>();
            foreach (var snake in snapshot.Snakes)
            {
                var whole = snake;
                if (SnakesTold.IsLean(snake))
                {
                    Assert.True(_kept.TryGetValue(snake.Guid, out var said), "A snake came without its name to a client that never heard it.");
                    whole = snake with { Id = said!.Id, Name = said.Name, Color = said.Color, Direction = said.Direction, Perks = said.Perks, PerkTiers = said.PerkTiers };
                }
                kept[snake.Guid] = whole;
                shown.Add(whole);
            }
            // A snake that is not in a snapshot is forgotten, as the server forgets it.
            _kept = kept;
            return shown;
        }
    }

    [Fact]
    public void AClientThatKeepsWhatItHeard_AlwaysHasEverySnakeAsItIs_AlsoWhenSnapshotsAreSkipped()
    {
        var random = new Random(7);
        var names = new[] { "Ana", "Bia", "Caio" };
        var colors = new[] { "#aa5500", "#00aa55" };
        var directions = new[] { "angular", "left", "up" };
        var perks = new[] { "magnet", "armor", "dash" };
        var room = Enumerable.Range(0, 6).Select(_ => Snake(Guid.NewGuid())).ToList();
        var client = new Client();
        SnapshotEvent? waiting = null;
        var skipped = 0;

        for (var round = 0; round < 4000; round++)
        {
            // Now and then a snake changes in what seldom changes; all of them change in the rest every time.
            for (var index = 0; index < room.Count; index++)
            {
                var snake = room[index] with { Score = round, Path = [round, index] };
                if (random.Next(40) == 0)
                    snake = random.Next(5) switch
                    {
                        0 => snake with { Name = names[random.Next(names.Length)] },
                        1 => snake with { Color = colors[random.Next(colors.Length)] },
                        2 => snake with { Direction = directions[random.Next(directions.Length)] },
                        3 => snake with { Perks = [.. snake.Perks ?? [], perks[random.Next(perks.Length)]] },
                        _ => snake with { PerkTiers = [random.Next(1, 4)] },
                    };
                if (random.Next(300) == 0) snake = Snake(Guid.NewGuid(), name: names[random.Next(names.Length)]);
                room[index] = snake;
            }
            // The part of the room this connection sees comes and goes.
            var seen = room.Where(_ => random.Next(8) != 0).ToList();
            var snapshot = new SnapshotEvent { Snakes = _told.For(Connection, [.. seen], new Dictionary<Guid, SnapshotSnake>(), owned: true) };
            if (waiting is not null) snapshot = SnakesTold.Merged(waiting, snapshot);
            // A slow link: the snapshot waits and the next is merged into it.
            if (random.Next(3) == 0)
            {
                waiting = snapshot;
                skipped++;
                continue;
            }
            waiting = null;

            var shown = client.Take(snapshot);

            Assert.Equal(seen.Count, shown.Count);
            for (var index = 0; index < seen.Count; index++)
            {
                var (is_, has) = (seen[index], shown[index]);
                Assert.Equal((is_.Guid, is_.Id, is_.Name, is_.Color, is_.Direction, is_.Score), (has.Guid, has.Id, has.Name, has.Color, has.Direction, has.Score));
                Assert.Equal(is_.Perks ?? [], has.Perks ?? []);
                Assert.Equal(is_.PerkTiers ?? [], has.PerkTiers ?? []);
                Assert.Equal(is_.Path, has.Path);
            }
        }
        Assert.True(skipped > 500);
    }
}
