using System;
using System.Linq;
using AgOpenGPS.Mobile.Core;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class PlanterTests
    {
        // Real output of the SeedControl firmware encoder (SeedControl README / ble_frame.h).
        private const string Vector = "01 01 0D 04 34 12 55 3D 01 00 5A 02 40 E2 01 00 85 09 00 00 "
            + "01 02 41 01 00 01 02 41 01 00 01 02 41 01 00 13 00 00 10 00";

        private static byte[] Bytes(string hex) => hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(h => Convert.ToByte(h, 16)).ToArray();

        [Test]
        public void TestVector_DecodesAsTheFirmwareSays()
        {
            byte[] b = Bytes(Vector);
            Assert.That(b.Length, Is.EqualTo(40));
            PlanterStatus s = PlanterStatus.Parse(b, DateTime.UtcNow);
            Assert.That(s, Is.Not.Null);
            Assert.That(s.Protocol, Is.EqualTo(1));
            Assert.That(s.ImplementType, Is.EqualTo(1), "precision planter");
            Assert.That(s.Working, Is.True);
            Assert.That(s.Simulation, Is.False);
            Assert.That(s.Dosing, Is.True);
            Assert.That(s.AnyAlarm, Is.True);
            Assert.That(s.AnyWarn, Is.False);
            Assert.That(s.Sequence, Is.EqualTo(0x1234));
            Assert.That(s.DistanceMeters, Is.EqualTo(812.37).Within(1e-9));
            Assert.That(s.SpeedKmh, Is.EqualTo(6.02).Within(1e-9));
            Assert.That(s.TotalHectares, Is.EqualTo(12.3456).Within(1e-9));
            Assert.That(s.TripHectares, Is.EqualTo(0.2437).Within(1e-9));
            Assert.That(s.Rows.Count, Is.EqualTo(4));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(s.Rows[i].State, Is.EqualTo(RowState.Ok));
                Assert.That(s.Rows[i].Reason, Is.EqualTo(RowReason.None));
                Assert.That(s.Rows[i].Seeds, Is.EqualTo(2));
                Assert.That(s.Rows[i].SpacingCm, Is.EqualTo(65));
                Assert.That(s.Rows[i].MissesPercent, Is.EqualTo(1));
                Assert.That(s.Rows[i].DoublesPercent, Is.EqualTo(0));
            }
            Assert.That(s.Rows[3].State, Is.EqualTo(RowState.Alarm));
            Assert.That(s.Rows[3].Reason, Is.EqualTo(RowReason.NoSeed));
            Assert.That(double.IsNaN(s.Rows[3].SpacingCm), Is.True, "0 = unknown");
            Assert.That(s.Rows[3].MissesPercent, Is.EqualTo(16));
        }

        [Test]
        public void BadMessages_AreRejected()
        {
            byte[] b = Bytes(Vector);
            Assert.That(PlanterStatus.Parse(b.Take(39).ToArray(), DateTime.UtcNow), Is.Null, "a row cut short (MTU not raised)");
            Assert.That(PlanterStatus.Parse(b.Take(19).ToArray(), DateTime.UtcNow), Is.Null);
            byte[] zeroRows = (byte[])b.Clone(); zeroRows[3] = 0;
            Assert.That(PlanterStatus.Parse(zeroRows, DateTime.UtcNow), Is.Null);
            byte[] tooMany = (byte[])b.Clone(); tooMany[3] = 17;
            Assert.That(PlanterStatus.Parse(tooMany, DateTime.UtcNow), Is.Null);
            byte[] v0 = (byte[])b.Clone(); v0[0] = 0;
            Assert.That(PlanterStatus.Parse(v0, DateTime.UtcNow), Is.Null);
            Assert.That(PlanterStatus.Parse(null, DateTime.UtcNow), Is.Null);
        }

        [Test]
        public void RowCount_ComesFromTheMessage_ForADrillToo()
        {
            // A seed drill with 6 sections: 20 + 30 bytes.
            var b = new byte[50];
            b[0] = 1; b[1] = 2; b[2] = 0x01; b[3] = 6;
            for (int i = 0; i < 6; i++) b[20 + 5 * i] = (byte)(i == 2 ? 0x22 : 0x01); // section 3: warn (2), blocked (2)
            PlanterStatus s = PlanterStatus.Parse(b, DateTime.UtcNow);
            Assert.That(s.ImplementType, Is.EqualTo(2));
            Assert.That(s.Rows.Count, Is.EqualTo(6));
            Assert.That(s.Rows[2].State, Is.EqualTo(RowState.Warn));
            Assert.That(s.Rows[2].Reason, Is.EqualTo(RowReason.Blocked));
        }

        [Test]
        public void NewerProtocol_WithExtraBytes_IsStillRead_AndUnknownStateIsNeverOk()
        {
            byte[] b = Bytes(Vector).Concat(new byte[] { 9, 9, 9 }).ToArray();
            b[0] = 2;
            b[20] = 0x07; // a state this version does not know
            PlanterStatus s = PlanterStatus.Parse(b, DateTime.UtcNow);
            Assert.That(s.Rows.Count, Is.EqualTo(4));
            Assert.That(s.Rows[0].State, Is.EqualTo(RowState.Warn));
        }

        [Test]
        public void Lights_ShowNoConnection_UntilAMessage_AndWhenItGoesStale()
        {
            var m = new PlanterMonitor();
            DateTime t = DateTime.UtcNow;
            var before = m.Lights(t);
            Assert.That(before.Count, Is.EqualTo(4));
            Assert.That(before.All(l => l.Light == RowLight.NoConnection), Is.True);

            Assert.That(m.OnStatus(Bytes(Vector), t), Is.True);
            var now = m.Lights(t.AddSeconds(0.2));
            Assert.That(now.Select(l => l.Light), Is.EqualTo(new[] { RowLight.Ok, RowLight.Ok, RowLight.Ok, RowLight.Alarm }));
            Assert.That(now[3].Reason, Is.EqualTo(RowReason.NoSeed));
            Assert.That(PlanterMonitor.ReasonLabel(now[3].Reason), Is.EqualTo("no seed"));

            Assert.That(m.Lights(t.AddSeconds(4)).All(l => l.Light == RowLight.NoConnection), Is.True, "no message for 4 s");
            m.OnStatus(Bytes(Vector), t.AddSeconds(4));
            m.SetConnected(false);
            Assert.That(m.Lights(t.AddSeconds(4)).All(l => l.Light == RowLight.NoConnection), Is.True, "link down");
        }

        [Test]
        public void Idle_WhenNotWorking()
        {
            byte[] b = Bytes(Vector);
            b[2] = 0;
            for (int i = 0; i < 4; i++) b[20 + 5 * i] = 0;
            var m = new PlanterMonitor();
            m.OnStatus(b, DateTime.UtcNow);
            Assert.That(m.Lights(DateTime.UtcNow).All(l => l.Light == RowLight.Idle), Is.True);
        }

        [Test]
        public void NewAlarm_ReportedOnce_OnlyWhenReallySeeding()
        {
            var m = new PlanterMonitor();
            DateTime t = DateTime.UtcNow;
            m.OnStatus(Bytes(Vector), t);
            Assert.That(m.TakeNewAlarms(), Is.EqualTo(new[] { 3 }));
            m.OnStatus(Bytes(Vector), t.AddSeconds(0.2));
            Assert.That(m.TakeNewAlarms(), Is.Empty, "still the same alarm");

            byte[] ok = Bytes(Vector); ok[35] = 0x01;
            m.OnStatus(ok, t.AddSeconds(0.4));
            m.OnStatus(Bytes(Vector), t.AddSeconds(0.6));
            Assert.That(m.TakeNewAlarms(), Is.EqualTo(new[] { 3 }), "red again after it cleared");

            var sim = new PlanterMonitor();
            byte[] s = Bytes(Vector); s[2] |= 0x02;
            sim.OnStatus(s, t);
            Assert.That(sim.TakeNewAlarms(), Is.Empty, "the planter's own simulation does not sound");
        }

        [Test]
        public void Info_Json()
        {
            PlanterInfo i = PlanterInfo.Parse("{\"device\":\"SeedControl\",\"implement\":\"planter\",\"rows\":4,\"row_spacing_m\":0.75,\"protocol\":1}");
            Assert.That(i.Device, Is.EqualTo("SeedControl"));
            Assert.That(i.Implement, Is.EqualTo("planter"));
            Assert.That(i.Rows, Is.EqualTo(4));
            Assert.That(i.RowSpacingMeters, Is.EqualTo(0.75));
            Assert.That(i.Protocol, Is.EqualTo(1));
            Assert.That(PlanterInfo.Parse("not json"), Is.Null);
        }
    }
}
