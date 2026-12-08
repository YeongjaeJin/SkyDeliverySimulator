using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OurCity.Maps;
using UnityEngine;

namespace OurCity.Tests
{
    public sealed class CityMapTests
    {
        string temp, csv, asc, root;
        MapStore store;
        MapRecord draft;

        [SetUp]
        public void Setup()
        {
            temp = Path.Combine(Path.GetTempPath(),"OurCity-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string sample = Path.Combine(Application.streamingAssetsPath,"SyntheticCity");
            csv = Path.Combine(temp,"buildings.csv");
            asc = Path.Combine(temp,"ground.asc");
            File.Copy(Path.Combine(sample,"buildings.csv"),csv);
            File.Copy(Path.Combine(sample,"ground.asc"),asc);
            root = Path.Combine(temp,"maps");
            store = new MapStore(root);
            draft = new MapRecord { name = "우리동네123", creationDate = "2026-12-08", east = 1000000, north = 2000000 };
            draft.footprints.name = draft.elevation.name = "Synthetic test";
            draft.footprints.fileName = "buildings.csv";
            draft.elevation.fileName = "ground.asc";
        }

        [TearDown] public void Cleanup() => Directory.Delete(temp,true);

        [Test]
        public void SampleMatchesSurveyAndCourtyardIsOpen()
        {
            var model = CityImporter.Generate(draft,csv,asc);
            Assert.IsFalse(Directory.Exists(root));
            Assert.AreEqual(100,draft.elevationReference);
            Assert.AreEqual(3,draft.buildings);
            Assert.AreEqual(1,draft.unknownHeights);
            Assert.That(model.terrain.vertices.Any(p => Vector3.Distance(p,new Vector3(500,5,0)) < 0.001f));
            Assert.That(model.terrain.vertices.Any(p => Vector3.Distance(p,new Vector3(0,-10,-500)) < 0.001f));
            foreach (var v in model.terrain.vertices)
                Assert.That(v.x*v.x+v.z*v.z,Is.LessThanOrEqualTo(250000.03f));
            var mesh = model.buildings;
            Assert.That(mesh.vertices.Any(p => Vector3.Distance(p,new Vector3(-120,19.6f,-20)) < 0.001f));
            Assert.That(mesh.vertices.Any(p => Vector3.Distance(p,new Vector3(140,47,30)) < 0.001f));
            Assert.That(mesh.vertices.Any(p => Vector3.Distance(p,new Vector3(40,12.8f,120)) < 0.001f));
            double roofArea = 0;
            for (int i = 0; i < mesh.triangles.Count; i += 3)
            {
                var a = mesh.vertices[mesh.triangles[i]];
                var b = mesh.vertices[mesh.triangles[i+1]];
                var c = mesh.vertices[mesh.triangles[i+2]];
                float normalY = Vector3.Cross(b-a,c-a).y;
                if (normalY == 0) continue;
                Assert.Greater(normalY,0);
                roofArea += normalY/2;
                Vector3 p = new Vector3(101,0,1);
                Assert.IsFalse(Vector3.Cross(b-a,p-a).y >= 0 && Vector3.Cross(c-b,p-b).y >= 0 &&
                    Vector3.Cross(a-c,p-c).y >= 0,"Courtyard covered by a roof.");
            }
            Assert.AreEqual(1600+4800-400+300+400,roofArea,0.01);
        }

        [Test]
        public void ReopenRenameDeleteRemainScopedToId()
        {
            var first = store.Create(draft,csv,asc,out var original);
            var second = store.Create(draft,csv,asc,out _);
            File.Move(csv,csv+".moved");
            File.Move(asc,asc+".moved");
            var reopened = new MapStore(root);
            var saved = reopened.Open(first.id,out var rebuilt);
            CollectionAssert.AreEqual(original.buildings.vertices,rebuilt.buildings.vertices);
            CollectionAssert.AreEqual(original.terrain.triangles,rebuilt.terrain.triangles);
            string metadata = JsonUtility.ToJson(saved);
            var renamed = reopened.Rename(first.id,"새 이름");
            Assert.AreEqual("새 이름",reopened.Open(first.id,out _).name);
            renamed.name = saved.name;
            Assert.AreEqual(metadata,JsonUtility.ToJson(renamed));
            reopened.Delete(first.id);
            Assert.AreEqual(second.id,reopened.List(new List<string>()).Single().id);
            Assert.AreEqual(draft.name,reopened.Open(second.id,out _).name);
            Assert.IsTrue(File.Exists(csv+".moved") && File.Exists(asc+".moved"));
        }

        [Test]
        public void InvalidImportsDoNotPublish()
        {
            var valid = store.Create(draft,csv,asc,out _);
            draft.radius = 1000;
            StringAssert.Contains("coverage",Assert.Throws<InvalidDataException>(() => store.Create(draft,csv,asc,out _)).Message);
            draft.radius = 500;
            string originalGrid = File.ReadAllText(asc);
            File.WriteAllText(asc,originalGrid.Replace("99 100 101","99 -9999 101"));
            StringAssert.Contains("NoData",Assert.Throws<InvalidDataException>(() => store.Create(draft,csv,asc,out _)).Message);
            File.WriteAllText(asc,originalGrid);
            File.WriteAllText(csv,"WKT,height_m\n\"POLYGON ((0 0,1 1,0 1,1 0,0 0))\",12");
            StringAssert.Contains("row 2",Assert.Throws<InvalidDataException>(() => store.Create(draft,csv,asc,out _)).Message);
            File.Delete(csv);
            Assert.Throws<FileNotFoundException>(() => store.Create(draft,csv,asc,out _));
            Directory.CreateDirectory(Path.Combine(root,".creating-abandoned"));
            Assert.AreEqual(valid.id,store.List(new List<string>()).Single().id);
            Assert.AreEqual(valid.id,store.Open(valid.id,out _).id);
        }
    }
}
