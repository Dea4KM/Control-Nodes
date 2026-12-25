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
    private const int Columns = 24;
    private const int Rows = 24;
    private const int CellSize = 20;
    private const int BoardSize = Columns * Rows;

    private readonly DispatcherQueueTimer _gameTimer;
    private readonly Random _random = new();
    private readonly List<Cell> _snake = new();

    private Direction _direction = Direction.Right;
    private Direction _queuedDirection = Direction.Right;
    private Cell _food;
    private GameState _state = GameState.Ready;
    private int _score;
    private int _bestScore;

    public MainWindow()
    {
        InitializeComponent();

        var windowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.Resize(new SizeInt32(1080, 760));

        _gameTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _gameTimer.Interval = TimeSpan.FromMilliseconds(145);
        _gameTimer.IsRepeating = true;
        _gameTimer.Tick += (_, _) => AdvanceGame();

        ResetSnake();
        DrawGame();
        UpdateScore();
        SetState(GameState.Ready);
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
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        TogglePause();
    }

    private void RestartButton_Click(object sender, RoutedEventArgs e)
    {
        StartNewGame();
    }

    private void GameRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Up:
            case VirtualKey.W:
                QueueDirection(Direction.Up);
                e.Handled = true;
                break;

            case VirtualKey.Down:
            case VirtualKey.S:
                QueueDirection(Direction.Down);
                e.Handled = true;
                break;

            case VirtualKey.Left:
            case VirtualKey.A:
                QueueDirection(Direction.Left);
                e.Handled = true;
                break;

            case VirtualKey.Right:
            case VirtualKey.D:
                QueueDirection(Direction.Right);
                e.Handled = true;
                break;

            case VirtualKey.Space:
            case VirtualKey.P:
                TogglePause();
                e.Handled = true;
                break;

            case VirtualKey.R:
                StartNewGame();
                e.Handled = true;
                break;

            case VirtualKey.Enter:
                if (_state == GameState.Paused || _state == GameState.Ready ||
                    _state == GameState.GameOver || _state == GameState.Won)
                {
                    if (_state == GameState.Paused)
                        ResumeGame();
                    else
                        StartNewGame();

                    e.Handled = true;
                }
                break;
        }
    }

    private void StartNewGame()
    {
        _score = 0;
        ResetSnake();
        UpdateScore();
        _gameTimer.Interval = TimeSpan.FromMilliseconds(145);
        SetState(GameState.Playing);
        _gameTimer.Start();
        DrawGame();
    }

    private void ResetSnake()
    {
        _snake.Clear();

        var center = new Cell(Columns / 2, Rows / 2);
        _snake.Add(center);
        _snake.Add(new Cell(center.X - 1, center.Y));
        _snake.Add(new Cell(center.X - 2, center.Y));

        _direction = Direction.Right;
        _queuedDirection = Direction.Right;
        PlaceFood();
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

    private void QueueDirection(Direction next)
    {
        if (_state != GameState.Playing || IsOpposite(next, _queuedDirection))
            return;

        _queuedDirection = next;
    }

    private static bool IsOpposite(Direction first, Direction second)
    {
        return (first == Direction.Up && second == Direction.Down) ||
               (first == Direction.Down && second == Direction.Up) ||
               (first == Direction.Left && second == Direction.Right) ||
               (first == Direction.Right && second == Direction.Left);
    }

    private void AdvanceGame()
    {
        if (_state != GameState.Playing || _snake.Count == 0)
            return;

        _direction = _queuedDirection;
        var head = _snake[0];

        var next = _direction switch
        {
            Direction.Up => new Cell(head.X, head.Y - 1),
            Direction.Down => new Cell(head.X, head.Y + 1),
            Direction.Left => new Cell(head.X - 1, head.Y),
            _ => new Cell(head.X + 1, head.Y)
        };

        if (next.X < 0 || next.X >= Columns || next.Y < 0 || next.Y >= Rows)
        {
            EndGame(won: false);
            return;
        }

        var eating = next == _food;
        var occupiedBody = eating ? _snake : _snake.Take(_snake.Count - 1);
        if (occupiedBody.Contains(next))
        {
            EndGame(won: false);
            return;
        }

        _snake.Insert(0, next);

        if (eating)
        {
            _score++;
            _bestScore = Math.Max(_bestScore, _score);
            UpdateScore();

            if (_snake.Count >= BoardSize)
            {
                EndGame(won: true);
                return;
            }

            PlaceFood();

            if (_score % 5 == 0)
            {
                var nextSpeed = Math.Max(75, 145 - (_score / 5 * 8));
                _gameTimer.Interval = TimeSpan.FromMilliseconds(nextSpeed);
            }
        }
        else
        {
            _snake.RemoveAt(_snake.Count - 1);
        }

        DrawGame();
    }

    private void EndGame(bool won)
    {
        _gameTimer.Stop();
        SetState(won ? GameState.Won : GameState.GameOver);
    }

    private void PlaceFood()
    {
        do
        {
            _food = new Cell(_random.Next(Columns), _random.Next(Rows));
        }
        while (_snake.Contains(_food));
    }

    private void DrawGame()
    {
        GameCanvas.Children.Clear();

        var gridBrush = Brush(24, 39, 59);
        for (var x = 0; x <= Columns; x++)
        {
            GameCanvas.Children.Add(new Line
            {
                X1 = x * CellSize,
                X2 = x * CellSize,
                Y1 = 0,
                Y2 = Rows * CellSize,
                Stroke = gridBrush,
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
                Stroke = gridBrush,
                StrokeThickness = 1
            });
        }

        var food = new Ellipse
        {
            Width = CellSize - 7,
            Height = CellSize - 7,
            Fill = Brush(255, 91, 137),
            Stroke = Brush(255, 181, 190),
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(food, _food.X * CellSize + 3.5);
        Canvas.SetTop(food, _food.Y * CellSize + 3.5);
        GameCanvas.Children.Add(food);

        for (var i = _snake.Count - 1; i >= 0; i--)
        {
            var isHead = i == 0;
            var shade = (byte)Math.Max(105, 208 - i * 4);
            var segment = new Rectangle
            {
                Width = CellSize - 3,
                Height = CellSize - 3,
                RadiusX = 5,
                RadiusY = 5,
                Fill = isHead ? Brush(185, 243, 107) : Brush(66, shade, 174)
            };

            Canvas.SetLeft(segment, _snake[i].X * CellSize + 1.5);
            Canvas.SetTop(segment, _snake[i].Y * CellSize + 1.5);
            GameCanvas.Children.Add(segment);
        }
    }

    private void UpdateScore()
    {
        ScoreText.Text = _score.ToString("000");
        BestText.Text = _bestScore.ToString("000");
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
            GameState.Won => "BOARD CLEARED",
            _ => "READY"
        };

        OverlayEyebrow.Text = state switch
        {
            GameState.Ready => "ARCADE 01  /  READY",
            GameState.Paused => "GAME PAUSED",
            GameState.GameOver => "RUN ENDED",
            GameState.Won => "PERFECT RUN",
            _ => ""
        };

        OverlayTitle.Text = state switch
        {
            GameState.Ready => "READY TO PLAY",
            GameState.Paused => "PAUSED",
            GameState.GameOver => "GAME OVER",
            GameState.Won => "BOARD CLEARED",
            _ => ""
        };

        OverlayMessage.Text = state switch
        {
            GameState.Ready => "Collect the glowing dots. Avoid the walls and your own tail.",
            GameState.Paused => $"Score: {_score:000}. Press Space or choose Resume when ready.",
            GameState.GameOver => $"You scored {_score:000}. Press R or choose Play Again to try once more.",
            GameState.Won => "You filled the entire board. That is an excellent run.",
            _ => ""
        };

        Overlay.Visibility = state == GameState.Playing ? Visibility.Collapsed : Visibility.Visible;

        PlayButton.Content = state switch
        {
            GameState.Ready => "START GAME",
            GameState.Paused => "RESUME",
            GameState.GameOver or GameState.Won => "PLAY AGAIN",
            _ => "RUNNING"
        };
        PlayButton.IsEnabled = state != GameState.Playing;

        PauseButton.IsEnabled = state == GameState.Playing;
        RestartButton.IsEnabled = state is GameState.Playing or GameState.Paused or GameState.GameOver or GameState.Won;
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        return new SolidColorBrush(Color.FromArgb(255, red, green, blue));
    }

    private readonly record struct Cell(int X, int Y);

    private enum Direction
    {
        Up,
        Down,
        Left,
        Right
    }

    private enum GameState
    {
        Ready,
        Playing,
        Paused,
        GameOver,
        Won
    }
}
