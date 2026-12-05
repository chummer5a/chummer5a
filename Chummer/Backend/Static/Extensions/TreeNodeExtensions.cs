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

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Chummer
{
    public static class TreeNodeExtensions
    {
        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DoThreadSafe(this TreeNode treNode, Action funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
                funcToRun();
            else
                treView.DoThreadSafe(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DoThreadSafe(this TreeNode treNode, Action<TreeNode> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
                funcToRun(treNode);
            else
                treView.DoThreadSafe(() => funcToRun(treNode), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DoThreadSafe(this TreeNode treNode, Action<CancellationToken> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
                funcToRun(token);
            else
                treView.DoThreadSafe(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void DoThreadSafe(this TreeNode treNode, Action<TreeNode, CancellationToken> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
                funcToRun(treNode, token);
            else
                treView.DoThreadSafe(t => funcToRun(treNode, t), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task DoThreadSafeAsync(this TreeNode treNode, Action funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                funcToRun();
                return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
            }
            else
                return treView.DoThreadSafeAsync(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task DoThreadSafeAsync(this TreeNode treNode, Action<TreeNode> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                funcToRun(treNode);
                return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
            }
            else
                return treView.DoThreadSafeAsync(() => funcToRun(treNode), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task DoThreadSafeAsync(this TreeNode treNode, Action<CancellationToken> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                funcToRun(token);
                return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
            }
            else
                return treView.DoThreadSafeAsync(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task DoThreadSafeAsync(this TreeNode treNode, Action<TreeNode, CancellationToken> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                funcToRun(treNode, token);
                return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
            }
            else
                return treView.DoThreadSafeAsync(t => funcToRun(treNode, t), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T DoThreadSafeFunc<T>(this TreeNode treNode, Func<T> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            return treView.IsNullOrDisposed() ? funcToRun() : treView.DoThreadSafeFunc(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T DoThreadSafeFunc<T>(this TreeNode treNode, Func<TreeNode, T> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            return treView.IsNullOrDisposed() ? funcToRun(treNode) : treView.DoThreadSafeFunc(() => funcToRun(treNode), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T DoThreadSafeFunc<T>(this TreeNode treNode, Func<CancellationToken, T> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            return treView.IsNullOrDisposed() ? funcToRun(token) : treView.DoThreadSafeFunc(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T DoThreadSafeFunc<T>(this TreeNode treNode, Func<TreeNode, CancellationToken, T> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            TreeView treView = treNode.TreeView;
            return treView.IsNullOrDisposed() ? funcToRun(treNode, token) : treView.DoThreadSafeFunc(t => funcToRun(treNode, t), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task<T> DoThreadSafeFuncAsync<T>(this TreeNode treNode, Func<T> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled<T>(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                T objReturn = funcToRun();
                return token.IsCancellationRequested ? Task.FromCanceled<T>(token) : Task.FromResult(objReturn);
            }
            else
                return treView.DoThreadSafeFuncAsync(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task<T> DoThreadSafeFuncAsync<T>(this TreeNode treNode, Func<TreeNode, T> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled<T>(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                T objReturn = funcToRun(treNode);
                return token.IsCancellationRequested ? Task.FromCanceled<T>(token) : Task.FromResult(objReturn);
            }
            else
                return treView.DoThreadSafeFuncAsync(() => funcToRun(treNode), token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task<T> DoThreadSafeFuncAsync<T>(this TreeNode treNode, Func<CancellationToken, T> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled<T>(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                T objReturn = funcToRun(token);
                return token.IsCancellationRequested ? Task.FromCanceled<T>(token) : Task.FromResult(objReturn);
            }
            else
                return treView.DoThreadSafeFuncAsync(funcToRun, token);
        }

        /// <summary>
        /// Syntactic sugar to process some code for a TreeNode in a way that runs it on the main thread if the node has a TreeView control associated with it.
        /// </summary>
        /// <param name="treNode">TreeNode to look at for a potential TreeView control.</param>
        /// <param name="funcToRun">Code to run.</param>
        /// <param name="token">Cancellation token to listen to.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Task<T> DoThreadSafeFuncAsync<T>(this TreeNode treNode, Func<TreeNode, CancellationToken, T> funcToRun, CancellationToken token = default)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled<T>(token);
            TreeView treView = treNode.TreeView;
            if (treView.IsNullOrDisposed())
            {
                T objReturn = funcToRun(treNode, token);
                return token.IsCancellationRequested ? Task.FromCanceled<T>(token) : Task.FromResult(objReturn);
            }
            else
                return treView.DoThreadSafeFuncAsync(t => funcToRun(treNode, t), token);
        }
    }
}
