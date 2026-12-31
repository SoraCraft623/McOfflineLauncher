namespace PixelSandbox2D.Core
{
    internal enum GameRunState
    {
        Running = 0,
        Paused = 1,
        GameOver = 2
    }

    internal sealed class GameInputState
    {
        public bool MoveLeft { get; set; }
        public bool MoveRight { get; set; }
        public bool JumpHeld { get; set; }
        public bool JumpJustPressed { get; set; }
        public bool MineHeld { get; set; }
        public bool PlaceHeld { get; set; }
        public bool PlaceJustPressed { get; set; }
        public bool ShiftHeld { get; set; }
        public double MouseScreenX { get; set; }
        public double MouseScreenY { get; set; }
        public bool MouseInsideViewport { get; set; }

        public void ResetAll()
        {
            MoveLeft = false;
            MoveRight = false;
            JumpHeld = false;
            JumpJustPressed = false;
            MineHeld = false;
            PlaceHeld = false;
            PlaceJustPressed = false;
            ShiftHeld = false;
            MouseInsideViewport = false;
        }

        public void ConsumeEdgeTriggers()
        {
            JumpJustPressed = false;
            PlaceJustPressed = false;
        }
    }
}
