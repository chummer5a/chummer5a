/*  This file is part of Chummer5a.
 *
 *  Chummer5a is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU General Public License as published by
 *  the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  Chummer5a is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU General Public License for more details.
 *
 *  You should have received a copy of the GNU General Public License
 *  along with Chummer5a.  If not, see <http://www.gnu.org/licenses/>.
 *
 *  You can obtain the full source code for Chummer5a at
 *  https://github.com/chummer5a/chummer5a
 */

using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.XPath;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Chummer.Tests
{
    [TestClass]
    public class SpiritFetteringTests
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public void FetteredSpirit_SaveAndLoad_StaysFettered()
        {
            CancellationToken token = TestContext.CancellationToken;
            FileInfo objFile = SaveCharacterWithFetteredSpirit("(Fettered Spirit).chum5", token);
            using (Character objCharacter = UnitTestUtils.LoadCharacter(objFile, token: token))
            {
                Spirit objSpirit = objCharacter.Spirits.Single();
                Assert.IsTrue(objSpirit.Fettered, "The spirit should still be fettered.");
                Assert.IsTrue(objSpirit.AllowFettering, "The Fettered box should still be enabled.");
                Assert.AreEqual(-1, objCharacter.MAG.AttributeModifiers, "Magic should still be reduced by 1.");
            }
        }

        [TestMethod]
        public void FetteredSpirit_SaveAndLoadAsync_StaysFettered()
        {
            FileInfo objFile = SaveCharacterWithFetteredSpirit("(Fettered Spirit Async).chum5", TestContext.CancellationToken);
            Utils.SafelyRunSynchronously(async t =>
            {
                Character objCharacter = await UnitTestUtils.LoadCharacterAsync(objFile, token: t).ConfigureAwait(false);
                try
                {
                    Spirit objSpirit = objCharacter.Spirits.Single();
                    Assert.IsTrue(await objSpirit.GetFetteredAsync(t).ConfigureAwait(false),
                                  "The spirit should still be fettered.");
                    Assert.IsTrue(await objSpirit.GetAllowFetteringAsync(t).ConfigureAwait(false),
                                  "The Fettered box should still be enabled.");
                    Assert.AreEqual(-1, await objCharacter.MAG.GetAttributeModifiersAsync(t).ConfigureAwait(false),
                                    "Magic should still be reduced by 1.");
                }
                finally
                {
                    await objCharacter.DisposeAsync().ConfigureAwait(false);
                }
            }, TestContext.CancellationToken);
        }

        [TestMethod]
        public void FetteredSprite_WithoutSpritePet_IsNotFettered()
        {
            const string strSprite = "<spirit><name>Crack Sprite</name><type>Sprite</type><fettered>True</fettered></spirit>";
            using (Character objCharacter = new Character())
            using (StringReader objReader = new StringReader(strSprite))
            {
                Spirit objSprite = new Spirit(objCharacter);
                objSprite.Load(new XPathDocument(objReader).CreateNavigator().SelectSingleNode("/spirit"), TestContext.CancellationToken);
                objCharacter.Spirits.Add(objSprite);
                Assert.IsFalse(objSprite.Fettered, "Only the Sprite Pet complex form allows fettering a sprite.");
                Assert.IsFalse(objSprite.AllowFettering);
            }
        }

        private static FileInfo SaveCharacterWithFetteredSpirit(string strFileName, CancellationToken token)
        {
            string strPath = Path.Combine(UnitTestUtils.CommonTestData.TestPathInfo.FullName, strFileName);
            using (Character objCharacter = new Character())
            {
                Spirit objSpirit = new Spirit(objCharacter) { Name = "Spirit of Fire", Force = 3 };
                objCharacter.Spirits.Add(objSpirit);
                // Same order as in the character window: the box has to be enabled before it can be checked.
                Assert.IsTrue(objSpirit.AllowFettering);
                objSpirit.Fettered = true;
                Assert.IsTrue(objSpirit.Fettered);
                Assert.AreEqual(-1, objCharacter.MAG.AttributeModifiers);
                Assert.IsTrue(objCharacter.Save(strPath, false, false, token: token));
            }

            return new FileInfo(strPath);
        }
    }
}
