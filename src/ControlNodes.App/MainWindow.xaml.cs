using Microsoft.UI;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;
using Windows.System;
using Windows.UI;

namespace ControlNodes;

public sealed partial class MainWindow : Window
{
    private const int Columns = 10;
    private const int Rows = 20;
    private const int CellSize = 30;

    private static readonly IReadOnlyDictionary<Tetromino, ShapeDefinition> Shapes =
        new Dictionary<Tetromino, ShapeDefinition>
        {
            [Tetromino.I] = new(4, [new(0, 1), new(1, 1), new(2, 1), new(3, 1)]),
            [Tetromino.O] = new(4, [new(1, 0), new(2, 0), new(1, 1), new(2, 1)]),
            [Tetromino.T] = new(3, [new(1, 0), new(0, 1), new(1, 1), new(2, 1)]),
            [Tetromino.J] = new(3, [new(0, 0), new(0, 1), new(1, 1), new(2, 1)]),
            [Tetromino.L] = new(3, [new(2, 0), new(0, 1), new(1, 1), new(2, 1)]),
            [Tetromino.S] = new(3, [new(1, 0), new(2, 0), new(0, 1), new(1, 1)]),
            [Tetromino.Z] = new(3, [new(0, 0), new(1, 0), new(1, 1), new(2, 1)])
        };

    private static readonly IReadOnlyDictionary<Tetromino, Color> PieceColors =
        new Dictionary<Tetromino, Color>
        {
            [Tetromino.I] = Color.FromArgb(255, 75, 220, 235),
            [Tetromino.O] = Color.FromArgb(255, 250, 205, 76),
            [Tetromino.T] = Color.FromArgb(255, 181, 116, 255),
            [Tetromino.J] = Color.FromArgb(255, 86, 133, 255),
            [Tetromino.L] = Color.FromArgb(255, 255, 159, 83),
            [Tetromino.S] = Color.FromArgb(255, 112, 220, 139),
            [Tetromino.Z] = Color.FromArgb(255, 255, 100, 125)
        };

    private static readonly int[] LinePoints = [0, 100, 300, 500, 800];

    private readonly DispatcherQueueTimer _gameTimer;
    private readonly Random _random = new();
    private readonly int[,] _board = new int[Rows, Columns];
    private readonly Queue<Tetromino> _nextPieces = new();

    private Piece _currentPiece;
    private Tetromino? _heldPiece;
    private GameState _state = GameState.Ready;
    private bool _holdUsed;
    private int _score;
    private int _bestScore;
    private int _lines;
    private int _level = 1;

    public MainWindow()
    {
        InitializeComponent();

        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.Resize(new SizeInt32(1120, 840));

        _gameTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _gameTimer.Interval = TimeSpan.FromMilliseconds(800);
        _gameTimer.IsRepeating = true;
        _gameTimer.Tick += (_, _) => AdvanceGame();

        PrepareNewRun();
        SetState(GameState.Ready);
        DrawGame();
    }

    private void GameRoot_Loaded(object sender, RoutedEventArgs e)
    {
        PlayButton.Focus(FocusState.Programmatic);
    }

    private void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_state == GameState.Paused)
            ResumeGame();
        else if (_state != GameState.Playing)
            StartNewGame();

        PlayButton.Focus(FocusState.Programmatic);
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        TogglePause();
        PauseButton.Focus(FocusState.Programmatic);
    }

    private void RestartButton_Click(object sender, RoutedEventArgs e)
    {
        StartNewGame();
        PlayButton.Focus(FocusState.Programmatic);
    }

    private void GameRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Left:
            case VirtualKey.A:
                if (_state == GameState.Playing)
                    MoveHorizontal(-1);
                e.Handled = true;
                break;

            case VirtualKey.Right:
            case VirtualKey.D:
                if (_state == GameState.Playing)
                    MoveHorizontal(1);
                e.Handled = true;
                break;

            case VirtualKey.Down:
            case VirtualKey.S:
                if (_state == GameState.Playing)
                    SoftDrop();
                e.Handled = true;
                break;

            case VirtualKey.Up:
            case VirtualKey.X:
                if (_state == GameState.Playing)
                    RotatePiece(1);
                e.Handled = true;
                break;

            case VirtualKey.Z:
                if (_state == GameState.Playing)
                    RotatePiece(-1);
                e.Handled = true;
                break;

            case VirtualKey.Space:
                if (_state == GameState.Playing)
                    HardDrop();
                e.Handled = true;
                break;

            case VirtualKey.C:
            case VirtualKey.LeftShift:
            case VirtualKey.RightShift:
                if (_state == GameState.Playing)
                    HoldCurrentPiece();
                e.Handled = true;
                break;

            case VirtualKey.P:
                TogglePause();
                e.Handled = true;
                break;

            case VirtualKey.R:
                StartNewGame();
                e.Handled = true;
                break;

            case VirtualKey.Enter:
                if (_state == GameState.Paused)
                    ResumeGame();
                else if (_state != GameState.Playing)
                    StartNewGame();
                e.Handled = true;
                break;
        }
    }

    private void StartNewGame()
    {
        _gameTimer.Stop();
        PrepareNewRun();
        SetState(GameState.Playing);
        _gameTimer.Start();
        DrawGame();
    }

    private void PrepareNewRun()
    {
        Array.Clear(_board, 0, _board.Length);
        _nextPieces.Clear();
        _heldPiece = null;
        _holdUsed = false;
        _score = 0;
        _lines = 0;
        _level = 1;

        EnsureNextPieces();
        _currentPiece = CreatePiece(_nextPieces.Dequeue());
        EnsureNextPieces();

        _gameTimer.Interval = TimeSpan.FromMilliseconds(GetDropInterval());
        UpdateStats();
    }

    private void EnsureNextPieces()
    {
        while (_nextPieces.Count < 7)
        {
            var bag = Enum.GetValues<Tetromino>().ToList();

            for (var i = bag.Count - 1; i > 0; i--)
            {
                var swapIndex = _random.Next(i + 1);
                (bag[i], bag[swapIndex]) = (bag[swapIndex], bag[i]);
            }

            foreach (var piece in bag)
                _nextPieces.Enqueue(piece);
        }
    }

    private static Piece CreatePiece(Tetromino type)
    {
        var definition = Shapes[type];
        return new Piece(type, (Columns - definition.Size) / 2, -1, 0);
    }

    private bool CanPlace(Piece piece)
    {
        foreach (var cell in GetCells(piece))
        {
            var x = piece.X + cell.X;
            var y = piece.Y + cell.Y;

            if (x < 0 || x >= Columns || y >= Rows)
                return false;

            if (y >= 0 && _board[y, x] != 0)
                return false;
        }

        return true;
    }

    private static Cell[] GetCells(Piece piece)
    {
        var definition = Shapes[piece.Type];
        var cells = definition.Cells;

        for (var turn = 0; turn < piece.Rotation; turn++)
        {
            cells = cells
                .Select(cell => new Cell(definition.Size - 1 - cell.Y, cell.X))
                .ToArray();
        }

        return cells;
    }

    private void MoveHorizontal(int direction)
    {
        var moved = _currentPiece with { X = _currentPiece.X + direction };
        if (!CanPlace(moved))
            return;

        _currentPiece = moved;
        DrawGame();
    }

    private void SoftDrop()
    {
        var moved = _currentPiece with { Y = _currentPiece.Y + 1 };

        if (CanPlace(moved))
        {
            _currentPiece = moved;
            _score++;
            _bestScore = Math.Max(_bestScore, _score);
            UpdateStats();
            DrawGame();
        }
        else
        {
            LockCurrentPiece();
        }
    }

    private void HardDrop()
    {
        var distance = 0;

        while (CanPlace(_currentPiece with { Y = _currentPiece.Y + 1 }))
        {
            _currentPiece = _currentPiece with { Y = _currentPiece.Y + 1 };
            distance++;
        }

        _score += distance * 2;
        _bestScore = Math.Max(_bestScore, _score);
        LockCurrentPiece();
    }

    private void RotatePiece(int direction)
    {
        if (_currentPiece.Type == Tetromino.O)
            return;

        var rotation = (_currentPiece.Rotation + direction + 4) % 4;
        int[] horizontalKicks = [0, -1, 1, -2, 2];
        int[] verticalKicks = [0, -1, 1];

        foreach (var vertical in verticalKicks)
        {
            foreach (var horizontal in horizontalKicks)
            {
                var rotated = _currentPiece with
                {
                    Rotation = rotation,
                    X = _currentPiece.X + horizontal,
                    Y = _currentPiece.Y + vertical
                };

                if (!CanPlace(rotated))
                    continue;

                _currentPiece = rotated;
                DrawGame();
                return;
            }
        }
    }

    private void HoldCurrentPiece()
    {
        if (_holdUsed)
            return;

        var outgoing = _currentPiece.Type;

        if (_heldPiece is null)
        {
            _heldPiece = outgoing;
            SpawnNextPiece();
        }
        else
        {
            var incoming = _heldPiece.Value;
            _heldPiece = outgoing;
            _currentPiece = CreatePiece(incoming);

            if (!CanPlace(_currentPiece))
            {
                EndGame();
                return;
            }
        }

        _holdUsed = true;
        DrawGame();
    }

    private void AdvanceGame()
    {
        if (_state != GameState.Playing)
            return;

        var moved = _currentPiece with { Y = _currentPiece.Y + 1 };

        if (CanPlace(moved))
        {
            _currentPiece = moved;
            DrawGame();
        }
        else
        {
            LockCurrentPiece();
        }
    }

    private void LockCurrentPiece()
    {
        var cells = GetCells(_currentPiece);

        if (cells.Any(cell => _currentPiece.Y + cell.Y < 0))
        {
            EndGame();
            return;
        }

        foreach (var cell in cells)
        {
            var x = _currentPiece.X + cell.X;
            var y = _currentPiece.Y + cell.Y;
            _board[y, x] = (int)_currentPiece.Type;
        }

        var cleared = ClearCompletedLines();
        if (cleared > 0)
        {
            _score += LinePoints[cleared] * _level;
            _lines += cleared;
            _level = 1 + _lines / 10;
        }

        _bestScore = Math.Max(_bestScore, _score);
        _holdUsed = false;
        UpdateStats();
        _gameTimer.Interval = TimeSpan.FromMilliseconds(GetDropInterval());

        SpawnNextPiece();
        DrawGame();
    }

    private int ClearCompletedLines()
    {
        var cleared = 0;

        for (var row = Rows - 1; row >= 0; row--)
        {
            var full = true;

            for (var column = 0; column < Columns; column++)
            {
                if (_board[row, column] != 0)
                    continue;

                full = false;
                break;
            }

            if (!full)
                continue;

            cleared++;

            for (var moveRow = row; moveRow > 0; moveRow--)
            {
                for (var column = 0; column < Columns; column++)
                    _board[moveRow, column] = _board[moveRow - 1, column];
            }

            for (var column = 0; column < Columns; column++)
                _board[0, column] = 0;

            row++;
        }

        return cleared;
    }

    private void SpawnNextPiece()
    {
        EnsureNextPieces();
        _currentPiece = CreatePiece(_nextPieces.Dequeue());
        EnsureNextPieces();

        if (!CanPlace(_currentPiece))
            EndGame();
    }

    private void EndGame()
    {
        _gameTimer.Stop();
        SetState(GameState.GameOver);
        UpdateStats();
    }

    private void PauseGame()
    {
        _gameTimer.Stop();
        SetState(GameState.Paused);
    }

    private void ResumeGame()
    {
        SetState(GameState.Playing);
        _gameTimer.Start();
    }

    private void TogglePause()
    {
        if (_state == GameState.Playing)
            PauseGame();
        else if (_state == GameState.Paused)
            ResumeGame();
    }

    private int GetDropInterval()
    {
        return Math.Max(85, 800 - (_level - 1) * 65);
    }

    private void SetState(GameState state)
    {
        _state = state;

        StateLabel.Text = state switch
        {
            GameState.Ready => "READY",
            GameState.Playing => "IN GAME",
            GameState.Paused => "PAUSED",
            GameState.GameOver => "GAME OVER",
            _ => "READY"
        };

        OverlayEyebrow.Text = state switch
        {
            GameState.Ready => "ARCADE 02  /  READY",
            GameState.Paused => "SESSION PAUSED",
            GameState.GameOver => "RUN ENDED",
            _ => string.Empty
        };

        OverlayTitle.Text = state switch
        {
            GameState.Ready => "READY TO STACK?",
            GameState.Paused => "PAUSED",
            GameState.GameOver => "GAME OVER",
            _ => string.Empty
        };

        OverlayMessage.Text = state switch
        {
            GameState.Ready => "Fit the falling pieces together. Clear lines to score and level up.",
            GameState.Paused => $"Score: {_score:000000}  ·  Lines: {_lines}. Resume when you're ready.",
            GameState.GameOver => $"Final score: {_score:000000}. Press R or choose Play Again to start a new run.",
            _ => string.Empty
        };

        Overlay.Visibility = state == GameState.Playing
            ? Visibility.Collapsed
            : Visibility.Visible;

        PlayButton.Content = state switch
        {
            GameState.Ready => "START GAME",
            GameState.Paused => "RESUME",
            GameState.GameOver => "PLAY AGAIN",
            _ => "RUNNING"
        };
        PlayButton.IsEnabled = state != GameState.Playing;

        PauseButton.Content = "PAUSE";
        PauseButton.IsEnabled = state == GameState.Playing;
        RestartButton.IsEnabled = state != GameState.Ready;
    }

    private void UpdateStats()
    {
        ScoreText.Text = _score.ToString("000000");
        BestText.Text = _bestScore.ToString("000000");
        LinesText.Text = _lines.ToString("00");
        LevelText.Text = _level.ToString("00");
    }

    private void DrawGame()
    {
        GameCanvas.Children.Clear();

        for (var x = 0; x <= Columns; x++)
        {
            GameCanvas.Children.Add(new Line
            {
                X1 = x * CellSize,
                X2 = x * CellSize,
                Y1 = 0,
                Y2 = Rows * CellSize,
                Stroke = Brush(28, 42, 63),
                StrokeThickness = 1
            });
        }

        for (var y = 0; y <= Rows; y++)
        {
            GameCanvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = Columns * CellSize,
                Y1 = y * CellSize,
                Y2 = y * CellSize,
                Stroke = Brush(28, 42, 63),
                StrokeThickness = 1
            });
        }

        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Columns; x++)
            {
                if (_board[y, x] == 0)
                    continue;

                DrawBlock(GameCanvas, x, y, (Tetromino)_board[y, x]);
            }
        }

        if (_state is GameState.Playing or GameState.Paused)
        {
            var ghost = _currentPiece;
            while (CanPlace(ghost with { Y = ghost.Y + 1 }))
                ghost = ghost with { Y = ghost.Y + 1 };

            if (ghost.Y != _currentPiece.Y)
            {
                foreach (var cell in GetCells(ghost))
                {
                    var x = ghost.X + cell.X;
                    var y = ghost.Y + cell.Y;
                    if (y >= 0)
                        DrawBlock(GameCanvas, x, y, ghost.Type, isGhost: true);
                }
            }

            foreach (var cell in GetCells(_currentPiece))
            {
                var x = _currentPiece.X + cell.X;
                var y = _currentPiece.Y + cell.Y;
                if (y >= 0)
                    DrawBlock(GameCanvas, x, y, _currentPiece.Type);
            }
        }

        DrawPreview(HoldCanvas, _heldPiece);
        DrawPreview(NextCanvas, _nextPieces.Count > 0 ? _nextPieces.Peek() : null);
    }

    private static void DrawBlock(Canvas canvas, int x, int y, Tetromino type, bool isGhost = false)
    {
        var color = PieceColors[type];
        var block = new Rectangle
        {
            Width = CellSize - 3,
            Height = CellSize - 3,
            RadiusX = 5,
            RadiusY = 5,
            Fill = new SolidColorBrush(isGhost
                ? Color.FromArgb(48, color.R, color.G, color.B)
                : color),
            Stroke = new SolidColorBrush(isGhost
                ? Color.FromArgb(150, color.R, color.G, color.B)
                : Color.FromArgb(255, 255, 255, 255)),
            StrokeThickness = isGhost ? 1 : 0.8
        };

        Canvas.SetLeft(block, x * CellSize + 1.5);
        Canvas.SetTop(block, y * CellSize + 1.5);
        canvas.Children.Add(block);
    }

    private static void DrawPreview(Canvas canvas, Tetromino? type)
    {
        canvas.Children.Clear();

        if (type is null)
            return;

        const int previewCellSize = 22;
        const double previewSize = 120;
        var definition = Shapes[type.Value];
        var offsetX = (previewSize - definition.Size * previewCellSize) / 2;
        var offsetY = (108 - definition.Size * previewCellSize) / 2;

        foreach (var cell in definition.Cells)
        {
            var color = PieceColors[type.Value];
            var block = new Rectangle
            {
                Width = previewCellSize - 2,
                Height = previewCellSize - 2,
                RadiusX = 4,
                RadiusY = 4,
                Fill = new SolidColorBrush(color),
                Stroke = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)),
                StrokeThickness = 0.7
            };

            Canvas.SetLeft(block, offsetX + cell.X * previewCellSize + 1);
            Canvas.SetTop(block, offsetY + cell.Y * previewCellSize + 1);
            canvas.Children.Add(block);
        }
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }

    private readonly record struct Cell(int X, int Y);
    private readonly record struct Piece(Tetromino Type, int X, int Y, int Rotation);
    private sealed record ShapeDefinition(int Size, Cell[] Cells);

    private enum Tetromino
    {
        I = 1,
        O = 2,
        T = 3,
        J = 4,
        L = 5,
        S = 6,
        Z = 7
    }

    private enum GameState
    {
        Ready,
        Playing,
        Paused,
        GameOver
    }
}