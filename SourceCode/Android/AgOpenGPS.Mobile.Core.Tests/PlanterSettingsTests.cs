using System.Collections.Generic;
using AgOpenGPS.Mobile.Core;
using NUnit.Framework;

namespace AgOpenGPS.Mobile.Core.Tests
{
    public class PlanterSettingsTests
    {
        private const string Json = "{\"ver\":2,\"seedsp\":0.65,\"rowsp\":0.75,\"gap\":1.5,\"warnpct\":10,\"minspeed\":0.8,\"rate\":20,\"dose\":1,\"spot\":0,\"spotb\":10,\"spota\":10,\"spotofs\":0,\"en1\":1,\"en2\":1,\"en3\":1,\"en4\":1}";

        [Test]
        public void ReadsTheHandoffExample_AndTheTarget()
        {
            PlanterSettings s = PlanterSettings.Parse(Json);
            Assert.That(s.Version, Is.EqualTo(2));
            Assert.That(s.Get("seedsp"), Is.EqualTo(0.65));
            Assert.That(s.Values.Count, Is.EqualTo(15));
            Assert.That(s.TargetSeedsPerHa, Is.EqualTo(20513).Within(1));
            Assert.That(PlanterSettings.Parse("not json"), Is.Null);
        }

        [Test]
        public void ShownValues_InCentimetres_AndChecked()
        {
            PlanterSettingDef sp = PlanterSettings.Def("seedsp");
            Assert.That(PlanterSettings.ToShown(sp, 0.65), Is.EqualTo("65"));
            Assert.That(PlanterSettings.FromShown(sp, "18,5", out _), Is.EqualTo(0.19).Within(1e-9), "rounded to 1 cm, ',' accepted");
            Assert.That(PlanterSettings.FromShown(sp, "3", out string err), Is.Null);
            Assert.That(err, Is.EqualTo("out of range"));
            Assert.That(PlanterSettings.RangeText(sp), Is.EqualTo("5–200 cm"));
            PlanterSettingDef gap = PlanterSettings.Def("gap");
            Assert.That(PlanterSettings.ToShown(gap, 1.5), Is.EqualTo("1.5"));
            Assert.That(PlanterSettings.FromShown(PlanterSettings.Def("spotofs"), "-12", out _), Is.EqualTo(-10).Within(1e-9), "step 5 ms");
        }

        [Test]
        public void Commands_UseADot_AndStayShort()
        {
            var changes = new List<KeyValuePair<string, double>>();
            foreach (PlanterSettingDef d in PlanterSettings.All) changes.Add(new KeyValuePair<string, double>(d.Key, d.OnOff ? 1 : d.Max));
            List<string> cmds = PlanterSettings.Commands(changes);
            Assert.That(cmds.Count, Is.GreaterThan(1), "all 15 do not fit one command");
            foreach (string c in cmds)
            {
                Assert.That(System.Text.Encoding.UTF8.GetByteCount(c), Is.LessThan(PlanterSettings.MaxCommandBytes));
                Assert.That(c, Does.Not.Contain(","));
            }
            Assert.That(string.Join(";", cmds), Does.Contain("seedsp=2;").And.Contain("spotofs=300"));
            Assert.That(PlanterSettings.Commands(new[] { new KeyValuePair<string, double>("rate", 22.5) }), Is.EqualTo(new[] { "rate=22.5" }));
        }

        [Test]
        public void Replies()
        {
            Assert.That(PlanterSettings.ReplyOk("ok seedsp=0.65", out string m), Is.True);
            Assert.That(m, Is.EqualTo("seedsp=0.65"));
            Assert.That(PlanterSettings.ReplyOk("error seedsp: 0.05..2", out m), Is.False);
            Assert.That(m, Is.EqualTo("seedsp: 0.05..2"));
        }
    }
}
