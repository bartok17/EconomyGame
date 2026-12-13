using System.Collections.Generic;

namespace EconomyGame.Multiplayer
{
    public interface IRememberedAccountStore
    {
        IReadOnlyList<RememberedAccount> LoadAll();
        void SaveAll(IReadOnlyList<RememberedAccount> accounts);
    }
}
