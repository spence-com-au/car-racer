using System.Collections.Generic;
using CarRacer.Core.Driving;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SteeringSensitivityTests
    {
        private const float Dpi = 400f;

        [Fact]
        public void NormalIsTheDefaultAndChangesNothing()
        {
            Assert.Equal("Normal", SteeringSensitivity.Name(SteeringSensitivity.DefaultStep));
            Assert.Equal(1f, SteeringSensitivity.FullLockScale(SteeringSensitivity.DefaultStep));
        }

        [Fact]
        public void TheSettingCyclesThroughEveryStep()
        {
            var names = new List<string>();
            int step = SteeringSensitivity.DefaultStep;
            for (int i = 0; i < 4; i++)
            {
                step = SteeringSensitivity.Next(step);
                names.Add(SteeringSensitivity.Name(step));
            }

            Assert.Equal(new[] { "High", "Low", "Normal", "High" }, names);
        }

        [Theory]
        [InlineData(-1, "Low")]
        [InlineData(7, "High")]
        public void AStepOutOfRangeIsKeptInRange(int step, string name)
        {
            Assert.Equal(name, SteeringSensitivity.Name(step));
            Assert.Equal(SteeringSensitivity.FullLockScale(SteeringSensitivity.Clamp(step)), SteeringSensitivity.FullLockScale(step));
        }

        [Theory]
        [InlineData(0, 0.8f)]
        [InlineData(1, 0.6f)]
        [InlineData(2, 0.45f)]
        public void HigherSensitivityNeedsAShorterDragForFullLock(int step, float inches)
        {
            var layout = Layout(SteeringSensitivity.FullLockScale(step));
            Assert.Equal(inches * Dpi, layout.SteerRange, 2);

            var controls = new TouchControls();
            Drag(controls, layout, 400f, TouchStage.Began);
            Assert.True(Drag(controls, layout, 400f + 0.9f * inches * Dpi).Steer < 0.95f);
            Assert.Equal(1f, Drag(controls, layout, 400f + inches * Dpi).Steer, 4);
        }

        [Fact]
        public void TheButtonsStayWhereTheyAre()
        {
            var normal = Layout(1f);
            var high = Layout(SteeringSensitivity.FullLockScale(2));
            Assert.Equal(normal.ButtonRadius, high.ButtonRadius);
            Assert.Equal(normal.DriftCentre, high.DriftCentre);
            Assert.Equal(normal.ItemCentre, high.ItemCentre);
            Assert.Equal(normal.SteerZoneRight, high.SteerZoneRight);
        }

        private static TouchControlLayout Layout(float steerScale) =>
            new TouchControlLayout(1920f, 1080f, 0f, 0f, 1920f, 1080f, Dpi, steerScale: steerScale);

        private static DriverControls Drag(TouchControls controls, TouchControlLayout layout, float x, TouchStage stage = TouchStage.Held) =>
            controls.Update(new List<TouchPoint> { new TouchPoint(1, x, 300f, stage) }, layout, showGas: false);
    }
}
