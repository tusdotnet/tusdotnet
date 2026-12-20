using System.Collections.Generic;
using System.Threading.Tasks;
using tusdotnet.Interfaces;

namespace tusdotnet.test.Helpers
{
    internal class TestServerInMemoryFileLockProvider : ITusFileLockProvider
    {
        private readonly HashSet<string> LockedFiles = new();

        public Task<ITusFileLock> AquireLock(string fileId)
        {
            return Task.FromResult<ITusFileLock>(new TestServerInMemoryFileLock(fileId, this));
        }

        private class TestServerInMemoryFileLock : ITusFileLock
        {
            private readonly string _fileId;
            private readonly TestServerInMemoryFileLockProvider _provider;

            private bool _hasLock;

            public TestServerInMemoryFileLock(
                string fileId,
                TestServerInMemoryFileLockProvider provider
            )
            {
                _fileId = fileId;
                _provider = provider;
                _hasLock = false;
            }

            public Task<bool> Lock()
            {
                lock (_provider.LockedFiles)
                {
                    if (_provider.LockedFiles.Add(_fileId))
                    {
                        _hasLock = true;
                        return Task.FromResult(true);
                    }
                }

                return Task.FromResult(false);
            }

            public Task ReleaseIfHeld()
            {
                lock (_provider.LockedFiles)
                {
                    if (_hasLock)
                    {
                        _provider.LockedFiles.Remove(_fileId);
                        _hasLock = false;
                    }
                }

                return Task.FromResult(true);
            }
        }
    }
}
