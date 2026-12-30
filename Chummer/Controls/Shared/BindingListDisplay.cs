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
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NLog;

namespace Chummer.Controls.Shared
{
    public partial class BindingListDisplay<TType> : UserControl where TType : INotifyPropertyChanged
    {
        private static readonly Logger Log = LogManager.GetCurrentClassLogger();
        public PropertyChangedEventHandler ChildPropertyChanged { get; set; }
        private readonly ConcurrentHashSet<PropertyChangedAsyncEventHandler> _setChildPropertyChangedAsync =
            new ConcurrentHashSet<PropertyChangedAsyncEventHandler>();

        public event PropertyChangedAsyncEventHandler ChildPropertyChangedAsync
        {
            add => _setChildPropertyChangedAsync.TryAdd(value);
            remove => _setChildPropertyChangedAsync.Remove(value);
        }

        private int _intSuspendLayoutCount;
        private readonly Func<TType, Control> _funcCreateControl;  //Function to create a control out of a item
        private readonly Func<TType, CancellationToken, Control> _funcCreateControlWithCancel;  //Function to create a control out of a item
        private readonly bool _blnLoadVisibleOnly;
        private readonly List<ControlWithMetaData> _lstContentList = new List<ControlWithMetaData>(10);
        private readonly List<int> _lstDisplayIndex = new List<int>(10);
        private readonly IndexComparer _indexComparer;
        private bool[] _ablnRendered; // Not BitArray because read/write performance is much more important here than memory footprint
        private int _intOffScreenChunkSize = 8;
        private int _intListItemControlHeight;
        private bool _blnAllRendered;
        private Predicate<TType> _visibleFilter = _ => true;
        private Func<TType, CancellationToken, Task<bool>> _visibleFilterAsync = DefaultVisibleAsync;
        private IComparer<TType> _comparison;
        private IAsyncComparer<TType> _comparisonAsync;
        private CancellationTokenSource _objFilterCancellationTokenSource;
        private CancellationTokenSource _objSortCancellationTokenSource;

        public BindingListDisplay(ThreadSafeBindingList<TType> contents, Func<TType, Control> funcCreateControl, bool blnLoadVisibleOnly = true, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            InitializeComponent();
            Contents = contents ?? throw new ArgumentNullException(nameof(contents));
            _funcCreateControl = funcCreateControl;
            _funcCreateControlWithCancel = null;
            _blnLoadVisibleOnly = blnLoadVisibleOnly;
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                pnlDisplay.SuspendLayout();
            try
            {
                token.ThrowIfCancellationRequested();
                int intMaxControlHeight = 0;
                foreach (TType objLoopTType in Contents.AsEnumerableWithSideEffects())
                {
                    ControlWithMetaData objNewControl = new ControlWithMetaData(objLoopTType, this, false, token);
                    intMaxControlHeight = Math.Max(objNewControl.Control.PreferredSize.Height, intMaxControlHeight);
                    _lstContentList.Add(objNewControl);
                }

                if (intMaxControlHeight > 0)
                    ListItemControlHeight = intMaxControlHeight;

                int intLength = _lstContentList.Count;
                Control[] aobjControls = new Control[intLength];
                for (int i = 0; i < intLength; ++i)
                    aobjControls[i] = _lstContentList[i].Control;
                pnlDisplay.Controls.AddRange(aobjControls);
                _indexComparer = new IndexComparer(Contents);
                _comparison = _comparison ?? _indexComparer;
                _comparisonAsync = null;
                Contents.ListChangedAsync += ContentsChanged;
                ComputeDisplayIndex(token);
                BindingListDisplay_SizeChanged(null, null);
            }
            finally
            {
                if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                    pnlDisplay.ResumeLayout();
            }
        }

        public BindingListDisplay(ThreadSafeBindingList<TType> contents, Func<TType, CancellationToken, Control> funcCreateControl, bool blnLoadVisibleOnly = true, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            InitializeComponent();
            Contents = contents ?? throw new ArgumentNullException(nameof(contents));
            _funcCreateControl = null;
            _funcCreateControlWithCancel = funcCreateControl;
            _blnLoadVisibleOnly = blnLoadVisibleOnly;
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                pnlDisplay.SuspendLayout();
            try
            {
                token.ThrowIfCancellationRequested();
                int intMaxControlHeight = 0;
                foreach (TType objLoopTType in Contents.AsEnumerableWithSideEffects())
                {
                    ControlWithMetaData objNewControl = new ControlWithMetaData(objLoopTType, this, false, token);
                    intMaxControlHeight = Math.Max(objNewControl.Control.PreferredSize.Height, intMaxControlHeight);
                    _lstContentList.Add(objNewControl);
                }

                if (intMaxControlHeight > 0)
                    ListItemControlHeight = intMaxControlHeight;

                int intLength = _lstContentList.Count;
                Control[] aobjControls = new Control[intLength];
                for (int i = 0; i < intLength; ++i)
                    aobjControls[i] = _lstContentList[i].Control;
                pnlDisplay.Controls.AddRange(aobjControls);
                _indexComparer = new IndexComparer(Contents);
                _comparison = _comparison ?? _indexComparer;
                _comparisonAsync = null;
                Contents.ListChangedAsync += ContentsChanged;
                ComputeDisplayIndex(token);
                BindingListDisplay_SizeChanged(null, null);
            }
            finally
            {
                if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                    pnlDisplay.ResumeLayout();
            }
        }

        protected override void WndProc(ref Message m)
        {
            // If the last input came from the keyboard, every new button asks the main window to show keyboard cues (focus rectangles, underlined letters),
            // while every new label asks it to hide them. Each of these changes redraws every single window, so ignore the requests of rows that are just being added.
            if (m.Msg == 0x0127 /* WM_CHANGEUISTATE */ && _intSuspendLayoutCount > 0)
                return;
            base.WndProc(ref m);
        }

        private void BindingListDisplay_Load(object _, EventArgs e)
        {
            LoadScreenContent();
            Application.Idle += ApplicationOnIdle;
            Disposed += (o, args) => Application.Idle -= ApplicationOnIdle;
        }

        /// <summary>
        /// Base BindingList that represents all possible contents of the display, not necessarily all visible.
        /// </summary>
        public ThreadSafeBindingList<TType> Contents { get; private set; }

        public IEnumerable<Control> ContentControls => _lstContentList.Select(x => x.Control);

        public Panel DisplayPanel => pnlDisplay;

        private int ListItemControlHeight
        {
            get => _intListItemControlHeight;
            set
            {
                if (Interlocked.Exchange(ref _intListItemControlHeight, value) == value)
                    return;
                foreach (ControlWithMetaData objControl in _lstContentList)
                {
                    objControl.UpdateHeight();
                }
            }
        }

        private async Task SetListItemControlHeightAsync(int value, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (Interlocked.Exchange(ref _intListItemControlHeight, value) == value)
                return;
            foreach (ControlWithMetaData objControl in _lstContentList)
            {
                await objControl.UpdateHeightAsync(token).ConfigureAwait(false);
            }
        }

        private int _intDrawingPausedCount;
        private bool _blnDrawWholeList;

        /// <summary>
        /// Windows recalculates and redraws the visible list after every single window that is added to it, so pause that while rows are being added.
        /// Must be called on the UI thread.
        /// </summary>
        private void PauseDrawing()
        {
            if (++_intDrawingPausedCount == 1 && pnlDisplay.IsHandleCreated)
                pnlDisplay.SetDrawingEnabled(false);
        }

        /// <summary>
        /// Counterpart to PauseDrawing(). Must be called on the UI thread.
        /// </summary>
        /// <param name="lstNewRows">Rows that were added in the meantime. If null, the whole list is drawn again.</param>
        private void ResumeDrawing(List<Control> lstNewRows)
        {
            if (--_intDrawingPausedCount != 0)
            {
                // Rows are still being added elsewhere, so whoever finishes last has to draw the rows that were added here, too
                _blnDrawWholeList = true;
                return;
            }
            bool blnDrawWholeList = _blnDrawWholeList || lstNewRows == null;
            _blnDrawWholeList = false;
            if (!pnlDisplay.IsHandleCreated)
                return;
            pnlDisplay.SetDrawingEnabled(true);
            if (blnDrawWholeList)
                pnlDisplay.DrawWithChildren();
            else
            {
                foreach (Control objRow in lstNewRows)
                {
                    if (objRow.IsHandleCreated)
                        objRow.DrawWithChildren();
                }
            }
        }

        /// <summary>
        /// Rows that have already been shown stay on screen, so they have to move as soon as the order changes. Otherwise they end up on top of other rows,
        /// because the rows far away from the visible part are only loaded again once the user scrolls there.
        /// Must be called on the UI thread.
        /// </summary>
        private void MoveShownRows()
        {
            PauseDrawing();
            try
            {
                for (int i = 0; i < _lstDisplayIndex.Count; ++i)
                {
                    if (_ablnRendered[i])
                        continue;
                    ControlWithMetaData item = _lstContentList[_lstDisplayIndex[i]];
                    if (!item.HasBeenShown)
                        continue;
                    item.Control.Location = new Point(0, i * ListItemControlHeight);
                    item.Control.Visible = true;
                    _ablnRendered[i] = true;
                }
            }
            finally
            {
                ResumeDrawing(null);
            }
        }

        private void LoadRange(int min, int max, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            min = Math.Max(0, min);
            max = Math.Min(_lstDisplayIndex.Count, max);
            if (_ablnRendered.FirstMatching(false, min, max) < 0)
                return;
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                pnlDisplay.DoThreadSafe(x => x.SuspendLayout(), token);
            List<Control> lstNewRows = new List<Control>(Math.Max(0, max - min));
            pnlDisplay.DoThreadSafe(PauseDrawing);
            try
            {
                for (int i = min; i < max; ++i)
                {
                    if (_ablnRendered[i])
                        continue;

                    ControlWithMetaData item = _lstContentList[_lstDisplayIndex[i]];
                    int intLocal = i;
                    item.Control.DoThreadSafe(x =>
                    {
                        x.Location = new Point(0, intLocal * ListItemControlHeight);
                        x.Visible = true;
                        lstNewRows.Add(x);
                    }, token);
                    item.HasBeenShown = true;
                    _ablnRendered[i] = true;
                }
            }
            finally
            {
                try
                {
                    if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                        pnlDisplay.DoThreadSafe(x => x.ResumeLayout(), token);
                }
                finally
                {
                    // Must also happen if the token was cancelled in the meantime, otherwise the list would stay blank
                    pnlDisplay.DoThreadSafe(() => ResumeDrawing(lstNewRows));
                }
            }
        }

        private async Task LoadRangeAsync(int min, int max, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            min = Math.Max(0, min);
            max = Math.Min(_lstDisplayIndex.Count, max);
            if (_ablnRendered.FirstMatching(false, min, max) < 0)
                return;
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                await pnlDisplay.DoThreadSafeAsync(x => x.SuspendLayout(), token: token).ConfigureAwait(false);
            await pnlDisplay.DoThreadSafeAsync(PauseDrawing, CancellationToken.None).ConfigureAwait(false);
            try
            {
                for (int i = min; i < max; ++i)
                {
                    if (_ablnRendered[i])
                        continue;

                    ControlWithMetaData item = _lstContentList[_lstDisplayIndex[i]];
                    int intLocal = i;
                    await (await item.GetControlAsync(token).ConfigureAwait(false)).DoThreadSafeAsync(x =>
                    {
                        x.Location = new Point(0, intLocal * ListItemControlHeight);
                        x.Visible = true;
                    }, token: token).ConfigureAwait(false);
                    item.HasBeenShown = true;
                    _ablnRendered[i] = true;
                }
            }
            finally
            {
                try
                {
                    if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                        await pnlDisplay.DoThreadSafeAsync(x => x.ResumeLayout(), token: token).ConfigureAwait(false);
                }
                finally
                {
                    // Must also happen if the token was cancelled in the meantime, otherwise the list would stay blank.
                    // The user may have scrolled while rows were being added, so draw everything again.
                    await pnlDisplay.DoThreadSafeAsync(() => ResumeDrawing(null), CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        private void ComputeDisplayIndex(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            List<ValueTuple<TType, int>> objTTypeList = new List<ValueTuple<TType, int>>(_lstContentList.Count);
            for (int i = 0; i < _lstContentList.Count; ++i)
            {
                ControlWithMetaData objLoopControl = _lstContentList[i];
                if (objLoopControl.Visible)
                {
                    objTTypeList.Add(new ValueTuple<TType, int>(objLoopControl.Item, i));
                }
            }

            token.ThrowIfCancellationRequested();
            objTTypeList.Sort((x, y) => _comparison.Compare(x.Item1, y.Item1));
            token.ThrowIfCancellationRequested();
            int intDisplayIndexCount = _lstDisplayIndex.Count;

            // Array is temporary and of primitives, so stackalloc used instead of List.ToArray() (which would put the array on the heap) when possible
            int[] aintSharedOldDisplayIndexes = intDisplayIndexCount > Utils.MaxStackLimit32BitTypes
                ? ArrayPool<int>.Shared.Rent(intDisplayIndexCount)
                : null;
            try
            {
                token.ThrowIfCancellationRequested();
                // ReSharper disable once MergeConditionalExpression
#pragma warning disable IDE0029 // Use coalesce expression
                Span<int> aintOldDisplayIndex = aintSharedOldDisplayIndexes != null
                    ? aintSharedOldDisplayIndexes
                    : stackalloc int[intDisplayIndexCount];
#pragma warning restore IDE0029 // Use coalesce expression
                for (int i = 0; i < intDisplayIndexCount; ++i)
                    aintOldDisplayIndex[i] = _lstDisplayIndex[i];
                _lstDisplayIndex.Clear();
                _lstDisplayIndex.AddRange(objTTypeList.Select(x => x.Item2));
                intDisplayIndexCount = _lstDisplayIndex.Count;

                if (_ablnRendered == null || _ablnRendered.Length != intDisplayIndexCount)
                    _ablnRendered = new bool[intDisplayIndexCount];
                else
                {
                    for (int i = 0; i < _ablnRendered.Length; ++i)
                    {
                        _ablnRendered[i] &= _lstDisplayIndex[i] == aintOldDisplayIndex[i];
                    }
                }
            }
            finally
            {
                if (aintSharedOldDisplayIndexes != null)
                    ArrayPool<int>.Shared.Return(aintSharedOldDisplayIndexes);
            }

            pnlDisplay.DoThreadSafe(MoveShownRows, token);
        }

        private async Task ComputeDisplayIndexAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            List<ValueTuple<TType, int>> objTTypeList = new List<ValueTuple<TType, int>>(_lstContentList.Count);
            for (int i = 0; i < _lstContentList.Count; ++i)
            {
                ControlWithMetaData objLoopControl = _lstContentList[i];
                if (objLoopControl.Visible)
                {
                    objTTypeList.Add(new ValueTuple<TType, int>(objLoopControl.Item, i));
                }
            }

            if (_comparisonAsync != null)
                await objTTypeList.SortAsync((x, y, t) => _comparisonAsync.CompareAsync(x.Item1, y.Item1, t), token).ConfigureAwait(false);
            else
                await objTTypeList.SortAsync((x, y, t) => DefaultCompareAsync(_comparison, x.Item1, y.Item1, t), token).ConfigureAwait(false);

            // Can't use stackalloc in async methods, so always use array pool instead
            using (new FetchSafelyFromArrayPool<int>(ArrayPool<int>.Shared, _lstDisplayIndex.Count, out int[] aintOldDisplayIndex))
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < _lstDisplayIndex.Count; ++i)
                    aintOldDisplayIndex[i] = _lstDisplayIndex[i];
                _lstDisplayIndex.Clear();
                _lstDisplayIndex.AddRange(objTTypeList.Select(x => x.Item2));

                if (_ablnRendered == null || _ablnRendered.Length != _lstDisplayIndex.Count)
                    _ablnRendered = new bool[_lstDisplayIndex.Count];
                else
                {
                    for (int i = 0; i < _ablnRendered.Length; ++i)
                    {
                        _ablnRendered[i] &= _lstDisplayIndex[i] == aintOldDisplayIndex[i];
                    }
                }
            }

            await pnlDisplay.DoThreadSafeAsync(MoveShownRows, token).ConfigureAwait(false);
        }

        private void LoadScreenContent(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            // Showing rows before this list is on screen would create all of their windows on WinForms' hidden parking window
            if (_lstContentList.Count == 0 || ListItemControlHeight == 0 || !Created)
                return;

            int toload = _blnLoadVisibleOnly
                ? NumVisibleElements
                : _lstContentList.Count;

            int top = VerticalScroll.Value / ListItemControlHeight;

            LoadRange(top, top + toload, token);
        }

        private async Task LoadScreenContentAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            // Showing rows before this list is on screen would create all of their windows on WinForms' hidden parking window
            if (_lstContentList.Count == 0 || ListItemControlHeight == 0 || !Created)
                return;

            int toload = _blnLoadVisibleOnly
                ? await GetNumVisibleElementsAsync(token).ConfigureAwait(false)
                : _lstContentList.Count;

            int top = VerticalScroll.Value / ListItemControlHeight;

            await LoadRangeAsync(top, top + toload, token).ConfigureAwait(false);
        }

        private int NumVisibleElements
        {
            get
            {
                if (_lstContentList.Count == 0 || ListItemControlHeight == 0)
                    return 0;
                return Math.Min(this.DoThreadSafeFunc(x => x.Height) / ListItemControlHeight + 2, _lstContentList.Count);
            }
        }

        private async Task<int> GetNumVisibleElementsAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (_lstContentList.Count == 0 || ListItemControlHeight == 0)
                return 0;
            return Math.Min(await this.DoThreadSafeFuncAsync(x => x.Height, token).ConfigureAwait(false) / ListItemControlHeight + 2, _lstContentList.Count);
        }

        private void ResetDisplayPanelHeight(int intNumVisible = -1, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            int intMyHeight = this.DoThreadSafeFunc(x => x.Height, token);
            pnlDisplay.DoThreadSafe(x => x.Height = Math.Max(intMyHeight,
                                                             (intNumVisible >= 0 ? intNumVisible : _lstContentList.Count(y => y.Visible)) * ListItemControlHeight), token);
        }

        private async Task ResetDisplayPanelHeightAsync(int intNumVisible = -1, CancellationToken token = default)
        {
            int intMyHeight = await this.DoThreadSafeFuncAsync(x => x.Height, token: token).ConfigureAwait(false);
            await pnlDisplay.DoThreadSafeAsync(x => x.Height = Math.Max(intMyHeight,
                    (intNumVisible >= 0 ? intNumVisible : _lstContentList.Count(y => y.Visible)) *
                    ListItemControlHeight),
                token: token).ConfigureAwait(false);
        }

        private void RedrawControl(ControlWithMetaData item, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            _blnAllRendered = false;
            int intNumVisible = _lstContentList.Count(x => x.Visible);
            if (item.Visible)
                --intNumVisible;
            item.RefreshVisible(token);
            if (item.Visible)
                ++intNumVisible;
            ResetDisplayPanelHeight(intNumVisible, token);
            ComputeDisplayIndex(token);
            LoadScreenContent(token);
        }

        private void RedrawControls(IEnumerable<ControlWithMetaData> lstToClear, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            _blnAllRendered = false;
            int intNumVisible = _lstContentList.Count(x => x.Visible);
            foreach (ControlWithMetaData item in lstToClear)
            {
                if (item.Visible)
                    --intNumVisible;
                item.RefreshVisible(token);
                if (item.Visible)
                    ++intNumVisible;
            }
            ResetDisplayPanelHeight(intNumVisible, token);
            ComputeDisplayIndex(token);
            LoadScreenContent(token);
        }

        private async Task RedrawControlAsync(ControlWithMetaData item, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            _blnAllRendered = false;
            int intNumVisible = _lstContentList.Count(x => x.Visible);
            if (item.Visible)
                --intNumVisible;
            await item.RefreshVisibleAsync(token).ConfigureAwait(false);
            if (item.Visible)
                ++intNumVisible;
            await ResetDisplayPanelHeightAsync(intNumVisible, token).ConfigureAwait(false);
            await ComputeDisplayIndexAsync(token).ConfigureAwait(false);
            await LoadScreenContentAsync(token).ConfigureAwait(false);
        }

        private async Task RedrawControlsAsync(IEnumerable<ControlWithMetaData> lstToClear, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            _blnAllRendered = false;
            int intNumVisible = _lstContentList.Count(x => x.Visible);
            foreach (ControlWithMetaData item in lstToClear)
            {
                if (item.Visible)
                    --intNumVisible;
                await item.RefreshVisibleAsync(token).ConfigureAwait(false);
                if (item.Visible)
                    ++intNumVisible;
            }
            await ResetDisplayPanelHeightAsync(intNumVisible, token).ConfigureAwait(false);
            await ComputeDisplayIndexAsync(token).ConfigureAwait(false);
            await LoadScreenContentAsync(token).ConfigureAwait(false);
        }

        private void ApplicationOnIdle(object sender, EventArgs eventArgs)
        {
            if (_blnAllRendered)
                return;
            int intHeight = ListItemControlHeight;
            if (intHeight == 0 || !Visible)
                return;
            // Only prepare rows up to one page above and below what is on screen, the rest follows when the user scrolls there
            int intPage = Height / intHeight + 2;
            int intTop = VerticalScroll.Value / intHeight;
            int intLast = _blnLoadVisibleOnly ? Math.Min(_lstDisplayIndex.Count, intTop + 2 * intPage) : _lstDisplayIndex.Count;
            int firstUnrendered = _ablnRendered.FirstMatching(false, _blnLoadVisibleOnly ? Math.Max(0, intTop - intPage) : 0);
            if (firstUnrendered == -1 || firstUnrendered >= intLast)
            {
                if (_ablnRendered.FirstMatching(false) == -1)
                    _blnAllRendered = true;
                return;
            }

            int end = _ablnRendered.FirstMatching(true, firstUnrendered);
            if (end == -1 || end > intLast)
                end = intLast;

            end = Math.Min(end, firstUnrendered + _intOffScreenChunkSize);
            using (new FetchSafelyFromSafeObjectPool<Stopwatch>(Utils.StopwatchPool, out Stopwatch sw))
            {
                try
                {
                    CancellationToken objToken1 = _objFilterCancellationTokenSource?.Token ?? default;
                    objToken1.ThrowIfCancellationRequested();
                    CancellationToken objToken2 = _objSortCancellationTokenSource?.Token ?? default;
                    objToken2.ThrowIfCancellationRequested();
                    using (CancellationTokenSource objJoinedSource = CancellationTokenSource.CreateLinkedTokenSource(objToken1, objToken2))
                    {
                        CancellationToken objJoinedToken = objJoinedSource.Token;
                        objJoinedToken.ThrowIfCancellationRequested();
                        sw.Start();

                        if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                            pnlDisplay.SuspendLayout();
                        try
                        {
                            LoadRange(firstUnrendered, end, objJoinedToken);
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                                pnlDisplay.ResumeLayout();
                        }

                        sw.Stop();

                        if (sw.ElapsedMilliseconds > 100)
                        {
                            if (_intOffScreenChunkSize > 1)
                            {
                                int intDivisor = 2;
                                for (long lngTemp = sw.ElapsedMilliseconds / 2; lngTemp > 100 && intDivisor < int.MaxValue / 2; lngTemp /= 2)
                                    intDivisor *= 2;
                                _intOffScreenChunkSize = _intOffScreenChunkSize.DivAwayFromZero(intDivisor);
                                Log.Trace("Offscreen chunk render size decreased to " +
                                          _intOffScreenChunkSize.ToString(GlobalSettings.InvariantCultureInfo));
                            }
                        }
                        else if (sw.ElapsedMilliseconds < 50 && _intOffScreenChunkSize < ushort.MaxValue)
                        {
                            int intMaxFactor = ((int)ushort.MaxValue).DivAwayFromZero(_intOffScreenChunkSize);
                            int intFactor = 2;
                            for (long lngTemp = sw.ElapsedMilliseconds * 2; lngTemp < 50 && intFactor < intMaxFactor; lngTemp *= 2)
                                intFactor *= 2;
                            _intOffScreenChunkSize = Math.Min(_intOffScreenChunkSize * intFactor, ushort.MaxValue);
                            Log.Trace("Offscreen chunk render size increased to " +
                                      _intOffScreenChunkSize.ToString(GlobalSettings.InvariantCultureInfo));
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    //swallow this
                }
            }
        }

        public void Filter(Predicate<TType> predicate, Func<TType, CancellationToken, Task<bool>> predicateAsync = null, bool forceRefresh = false)
        {
            if (ReferenceEquals(Interlocked.Exchange(ref _visibleFilter, predicate), predicate) && !forceRefresh)
                return;
            _visibleFilterAsync = predicateAsync ?? ((x, y) => DefaultVisibleAsync(predicate, x, y));

            CancellationTokenSource objNewSource = new CancellationTokenSource();
            CancellationTokenSource objOldSource = Interlocked.Exchange(ref _objFilterCancellationTokenSource, objNewSource);
            if (objOldSource != null)
            {
                objOldSource.Cancel(false);
                objOldSource.Dispose();
            }
            CancellationToken token = objNewSource.Token;
            try
            {
                if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                    pnlDisplay.DoThreadSafe(x => x.SuspendLayout(), token);
                try
                {
                    RedrawControls(_lstContentList, token);
                }
                finally
                {
                    if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                        pnlDisplay.DoThreadSafe(x => x.ResumeLayout(), token);
                }
            }
            catch (OperationCanceledException)
            {
                //swallow this
            }
        }

        public async Task FilterAsync(Predicate<TType> predicate, Func<TType, CancellationToken, Task<bool>> predicateAsync = null, bool forceRefresh = false, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (ReferenceEquals(Interlocked.Exchange(ref _visibleFilter, predicate), predicate) && !forceRefresh)
                return;
            _visibleFilterAsync = predicateAsync ?? ((x, y) => DefaultVisibleAsync(predicate, x, y));

            CancellationTokenSource objNewSource = new CancellationTokenSource();
            CancellationTokenSource objOldSource = Interlocked.Exchange(ref _objFilterCancellationTokenSource, objNewSource);
            if (objOldSource != null)
            {
                objOldSource.Cancel(false);
                objOldSource.Dispose();
            }
            try
            {
                using (CancellationTokenSource objJoinedSource = CancellationTokenSource.CreateLinkedTokenSource(token, objNewSource.Token))
                {
                    CancellationToken objJoinedToken = objJoinedSource.Token;
                    if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                        await pnlDisplay.DoThreadSafeAsync(x => x.SuspendLayout(), objJoinedToken).ConfigureAwait(false);
                    try
                    {
                        await RedrawControlsAsync(_lstContentList, objJoinedToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                            await pnlDisplay.DoThreadSafeAsync(x => x.ResumeLayout(), objJoinedToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                //swallow this
            }
        }

        public void Sort(IComparer<TType> comparison, IAsyncComparer<TType> comparisonAsync = null)
        {
            if (ReferenceEquals(Interlocked.Exchange(ref _comparison, comparison), comparison))
                return;
            _comparisonAsync = comparisonAsync;

            CancellationTokenSource objNewSource = new CancellationTokenSource();
            CancellationTokenSource objOldSource = Interlocked.Exchange(ref _objSortCancellationTokenSource, objNewSource);
            if (objOldSource != null)
            {
                objOldSource.Cancel(false);
                objOldSource.Dispose();
            }
            CancellationToken token = objNewSource.Token;
            try
            {
                if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                    pnlDisplay.DoThreadSafe(x => x.SuspendLayout(), token);
                try
                {
                    RedrawControls(_lstContentList, token);
                }
                finally
                {
                    if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                        pnlDisplay.DoThreadSafe(x => x.ResumeLayout(), token);
                }
            }
            catch (OperationCanceledException)
            {
                //swallow this
            }
        }

        public async Task SortAsync(IComparer<TType> comparison, IAsyncComparer<TType> comparisonAsync = null, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (ReferenceEquals(Interlocked.Exchange(ref _comparison, comparison), comparison))
                return;
            _comparisonAsync = comparisonAsync;

            CancellationTokenSource objNewSource = new CancellationTokenSource();
            CancellationTokenSource objOldSource = Interlocked.Exchange(ref _objSortCancellationTokenSource, objNewSource);
            if (objOldSource != null)
            {
                objOldSource.Cancel(false);
                objOldSource.Dispose();
            }
            try
            {
                using (CancellationTokenSource objJoinedSource = CancellationTokenSource.CreateLinkedTokenSource(token, objNewSource.Token))
                {
                    CancellationToken objJoinedToken = objJoinedSource.Token;
                    if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                        await pnlDisplay.DoThreadSafeAsync(x => x.SuspendLayout(), objJoinedToken).ConfigureAwait(false);
                    try
                    {
                        await RedrawControlsAsync(_lstContentList, objJoinedToken).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                            await pnlDisplay.DoThreadSafeAsync(x => x.ResumeLayout(), objJoinedToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                //swallow this
            }
        }

        private async Task ContentsChanged(object sender, ListChangedEventArgs eventArgs, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            int intNewIndex = eventArgs?.NewIndex ?? 0;
            IEnumerable<ControlWithMetaData> lstToRedraw;
            switch (eventArgs?.ListChangedType)
            {
                case ListChangedType.ItemChanged:
                    return;

                case ListChangedType.Reset:
                    if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                        await pnlDisplay.DoThreadSafeAsync(x => x.SuspendLayout(), token).ConfigureAwait(false);
                    try
                    {
                        foreach (ControlWithMetaData objLoopControl in _lstContentList)
                        {
                            await objLoopControl.CleanupAsync(token).ConfigureAwait(false);
                        }
                        _lstContentList.Clear();
                        await Contents.ForEachWithSideEffectsAsync(async (objLoopTType, t) => _lstContentList.Add(await ControlWithMetaData.GetNewAsync(objLoopTType, this, false, t).ConfigureAwait(false)), token).ConfigureAwait(false);
                        int intLength = _lstContentList.Count;
                        Control[] aobjControls = new Control[intLength];
                        for (int i = 0; i < intLength; ++i)
                            aobjControls[i] = _lstContentList[i].Control;
                        await pnlDisplay.DoThreadSafeAsync(x => x.Controls.AddRange(aobjControls), token).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                            await pnlDisplay.DoThreadSafeAsync(x => x.ResumeLayout(), token).ConfigureAwait(false);
                    }
                    await _indexComparer.ResetAsync(Contents, token).ConfigureAwait(false);
                    lstToRedraw = _lstContentList;
                    break;

                case ListChangedType.ItemAdded:
                    _lstContentList.Insert(intNewIndex, await ControlWithMetaData.GetNewAsync(await Contents.GetValueAtAsync(intNewIndex, token).ConfigureAwait(false), this, true, token).ConfigureAwait(false));
                    await _indexComparer.ResetAsync(Contents, token).ConfigureAwait(false);
                    lstToRedraw = intNewIndex == 0 ? _lstContentList : _lstContentList.Skip(intNewIndex);
                    break;

                case ListChangedType.ItemDeleted:
                    await _lstContentList[intNewIndex].CleanupAsync(token).ConfigureAwait(false);
                    _lstContentList.RemoveAt(intNewIndex);
                    await _indexComparer.ResetAsync(Contents, token).ConfigureAwait(false);
                    lstToRedraw = intNewIndex == 0 ? _lstContentList : _lstContentList.Skip(intNewIndex);
                    break;

                case ListChangedType.ItemMoved:
                    // Refresh the underlying lists, but do not refresh any displays
                    int intOldIndex = eventArgs.OldIndex;
                    int intDirection = intOldIndex < intNewIndex ? 1 : -1;
                    ControlWithMetaData objMovedControl = _lstContentList[intOldIndex];
                    int intLoopDisplayIndex = _lstDisplayIndex.IndexOf(intOldIndex);
                    int intFinalDisplayIndexValue = intLoopDisplayIndex >= 0 ? intNewIndex : -1;
                    bool blnFinalRenderedValue = intLoopDisplayIndex >= 0 && _ablnRendered[intLoopDisplayIndex];
                    for (int i = intOldIndex; i * intDirection < intNewIndex * intDirection; i += intDirection)
                    {
                        _lstContentList[i] = _lstContentList[i + intDirection];
                        int intDisplayIndex = _lstDisplayIndex.IndexOf(i + intDirection);
                        if (intDisplayIndex != -1)
                        {
                            if (intLoopDisplayIndex != -1)
                            {
                                _lstDisplayIndex[intLoopDisplayIndex] = _lstDisplayIndex[intDisplayIndex];
                                _ablnRendered[intLoopDisplayIndex] = _ablnRendered[intDisplayIndex];
                            }
                            else
                            {
                                intFinalDisplayIndexValue = i;
                                blnFinalRenderedValue = _ablnRendered[intDisplayIndex];
                            }
                            intLoopDisplayIndex = intDisplayIndex;
                        }
                    }
                    _lstContentList[intNewIndex] = objMovedControl;
                    if (intLoopDisplayIndex != -1)
                    {
                        _lstDisplayIndex[intLoopDisplayIndex] = intFinalDisplayIndexValue;
                        _ablnRendered[intLoopDisplayIndex] = blnFinalRenderedValue;
                    }
                    return;
                //case ListChangedType.PropertyDescriptorAdded:
                //    break;
                //case ListChangedType.PropertyDescriptorDeleted:
                //    break;
                //case ListChangedType.PropertyDescriptorChanged:
                //    break;
                default:
                    Utils.BreakIfDebug();
                    return;
            }
            if (lstToRedraw != null)
            {
                if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                    await pnlDisplay.DoThreadSafeAsync(x => x.SuspendLayout(), token).ConfigureAwait(false);
                try
                {
                    PropertyChangedEventArgs objArgs = new PropertyChangedEventArgs(nameof(Contents));
                    if (!_setChildPropertyChangedAsync.IsEmpty)
                    {
                        await ParallelExtensions.ForEachAsync(_setChildPropertyChangedAsync, (objEvent, t) => objEvent.Invoke(this, objArgs, t), token).ConfigureAwait(false);
                    }
                    if (ChildPropertyChanged != null)
                        await Utils.RunOnMainThreadAsync(() => ChildPropertyChanged?.Invoke(this, objArgs), token).ConfigureAwait(false);
                    await RedrawControlsAsync(lstToRedraw, token).ConfigureAwait(false);
                }
                finally
                {
                    if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                        await pnlDisplay.DoThreadSafeAsync(x => x.ResumeLayout(), token).ConfigureAwait(false);
                }
            }
        }

        private void BindingListDisplay_Scroll(object sender, ScrollEventArgs e)
        {
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                pnlDisplay.SuspendLayout();
            try
            {
                LoadScreenContent();
            }
            finally
            {
                if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                    pnlDisplay.ResumeLayout();
            }
        }

        private void BindingListDisplay_SizeChanged(object _, EventArgs e)
        {
            if (Interlocked.Increment(ref _intSuspendLayoutCount) == 1)
                pnlDisplay.SuspendLayout();
            try
            {
                pnlDisplay.Width = Width - SystemInformation.VerticalScrollBarWidth;
                ResetDisplayPanelHeight();
                foreach (Control control in pnlDisplay.Controls)
                {
                    if (control.AutoSize)
                    {
                        if (control.MinimumSize.Width > pnlDisplay.Width)
                            control.MinimumSize = new Size(pnlDisplay.Width, control.MinimumSize.Height);
                        if (control.MaximumSize.Width != pnlDisplay.Width)
                            control.MaximumSize = new Size(pnlDisplay.Width, control.MaximumSize.Height);
                        if (control.MinimumSize.Width < pnlDisplay.Width)
                            control.MinimumSize = new Size(pnlDisplay.Width, control.MinimumSize.Height);
                    }
                    else
                    {
                        control.Width = pnlDisplay.Width;
                    }
                }
                // Needed for safety reasons in case control size is decreased horizontally
                pnlDisplay.Width = Width - SystemInformation.VerticalScrollBarWidth;
            }
            finally
            {
                if (Interlocked.Decrement(ref _intSuspendLayoutCount) == 0)
                    pnlDisplay.ResumeLayout();
            }
        }

        private sealed class ControlWithMetaData : IDisposable, IAsyncDisposable
        {
            public TType Item { get; }

            public Control Control => _control ?? CreateControl();

            public bool HasBeenShown { get; set; }

            public Task<Control> GetControlAsync(CancellationToken token = default)
            {
                if (token.IsCancellationRequested)
                    return Task.FromCanceled<Control>(token);
                Control objControl = _control;
                return objControl != null ? Task.FromResult(objControl) : CreateControlAsync(token: token);
            }

            public bool Visible => _visible ?? (_visible = _parent._visibleFilter(Item)).Value;

            private readonly BindingListDisplay<TType> _parent;
            private Control _control;
            private bool? _visible;

            public ControlWithMetaData(TType item, BindingListDisplay<TType> parent, bool blnAddControlAfterCreation, CancellationToken token = default) : this(item, parent)
            {
                token.ThrowIfCancellationRequested();
                // Because binding list displays generally involve syncing the name label of child controls after-the-fact,
                // we need to create the control in the constructor (even if it isn't rendered) so that we can measure its
                // elements' widths and/or heights
                CreateControl(blnAddControlAfterCreation, token);
                if (item is INotifyPropertyChangedAsync objItem)
                {
                    if (objItem is IHasLockObject objHasLock)
                    {
                        try
                        {
                            using (objHasLock.LockObject.EnterWriteLock(token))
                                objItem.PropertyChangedAsync += item_ChangedEventAsync;
                        }
                        catch (ObjectDisposedException)
                        {
                            // swallow this
                        }
                    }
                    else
                        objItem.PropertyChangedAsync += item_ChangedEventAsync;
                }
                else if (item is INotifyPropertyChanged objItem2)
                {
                    if (objItem2 is IHasLockObject objHasLock)
                    {
                        try
                        {
                            using (objHasLock.LockObject.EnterWriteLock(token))
                                objItem2.PropertyChanged += item_ChangedEvent;
                        }
                        catch (ObjectDisposedException)
                        {
                            // swallow this
                        }
                    }
                    else
                        objItem2.PropertyChanged += item_ChangedEvent;
                }
            }

            private ControlWithMetaData(TType item, BindingListDisplay<TType> parent)
            {
                _parent = parent;
                Item = item;
            }

            public static async Task<ControlWithMetaData> GetNewAsync(TType item,
                BindingListDisplay<TType> parent, bool blnAddControlAfterCreation = true, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                ControlWithMetaData objReturn = new ControlWithMetaData(item, parent);
                try
                {
                    await objReturn.CreateControlAsync(blnAddControlAfterCreation, token).ConfigureAwait(false);
                    if (item is INotifyPropertyChangedAsync objItem)
                    {
                        if (objItem is IHasLockObject objHasLock)
                        {
                            try
                            {
                                IAsyncDisposable objLocker = await objHasLock.LockObject.EnterWriteLockAsync(token)
                                    .ConfigureAwait(false);
                                try
                                {
                                    token.ThrowIfCancellationRequested();
                                    objItem.PropertyChangedAsync += objReturn.item_ChangedEventAsync;
                                }
                                finally
                                {
                                    await objLocker.DisposeAsync().ConfigureAwait(false);
                                }
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem.PropertyChangedAsync += objReturn.item_ChangedEventAsync;
                    }
                    else if (item is INotifyPropertyChanged objItem2)
                    {
                        if (objItem2 is IHasLockObject objHasLock)
                        {
                            try
                            {
                                IAsyncDisposable objLocker = await objHasLock.LockObject.EnterWriteLockAsync(token)
                                    .ConfigureAwait(false);
                                try
                                {
                                    token.ThrowIfCancellationRequested();
                                    objItem2.PropertyChanged += objReturn.item_ChangedEvent;
                                }
                                finally
                                {
                                    await objLocker.DisposeAsync().ConfigureAwait(false);
                                }
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem2.PropertyChanged += objReturn.item_ChangedEvent;
                    }
                }
                catch
                {
                    await objReturn.DisposeAsync().ConfigureAwait(false);
                    throw;
                }

                return objReturn;
            }

            private void item_ChangedEvent(object sender, PropertyChangedEventArgs e)
            {
                bool changes = false;
                if (_visible != null && _visible.Value != _parent._visibleFilter(Item))
                {
                    changes = true;
                    _visible = !_visible;
                }

                if (!_parent._setChildPropertyChangedAsync.IsEmpty)
                {
                    List<Func<Task>> lstFuncs = new List<Func<Task>>(_parent._setChildPropertyChangedAsync.Count);
                    foreach (PropertyChangedAsyncEventHandler objEvent in _parent._setChildPropertyChangedAsync)
                        lstFuncs.Add(() => objEvent.Invoke(sender, e));
                    Utils.RunWithoutThreadLock(lstFuncs);
                }
                if (_parent.ChildPropertyChanged != null)
                    Utils.RunOnMainThread(() => _parent.ChildPropertyChanged?.Invoke(sender, e));
                if (changes)
                {
                    _parent.RedrawControl(this);
                }
            }

            private async Task item_ChangedEventAsync(object sender, PropertyChangedEventArgs e, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                bool changes = false;
                if (_visible != null && _visible.Value != await _parent._visibleFilterAsync(Item, token).ConfigureAwait(false))
                {
                    changes = true;
                    _visible = !_visible;
                }

                if (!_parent._setChildPropertyChangedAsync.IsEmpty)
                    await ParallelExtensions.ForEachAsync(_parent._setChildPropertyChangedAsync, (objEvent, t) => objEvent.Invoke(this, e, t), token).ConfigureAwait(false);
                if (_parent.ChildPropertyChanged != null)
                    await Utils.RunOnMainThreadAsync(() => _parent.ChildPropertyChanged?.Invoke(sender, e), token).ConfigureAwait(false);
                if (changes)
                {
                    await _parent.RedrawControlAsync(this, token).ConfigureAwait(false);
                }
            }

            /// <summary>
            /// Updates the height of the contained control if it exists. Necessary to ensure that the contained control doesn't get created prematurely.
            /// </summary>
            public void UpdateHeight()
            {
                _control?.DoThreadSafe(x =>
                {
                    int intParentControlHeight = _parent.ListItemControlHeight;
                    if (x.AutoSize)
                    {
                        if (x.MinimumSize.Height > intParentControlHeight)
                            x.MinimumSize = new Size(x.MinimumSize.Width, intParentControlHeight);
                        if (x.MaximumSize.Height != intParentControlHeight)
                            x.MaximumSize = new Size(x.MaximumSize.Width, intParentControlHeight);
                        if (x.MinimumSize.Height < intParentControlHeight)
                            x.MinimumSize = new Size(x.MinimumSize.Width, intParentControlHeight);
                    }
                    else
                    {
                        x.Height = intParentControlHeight;
                    }
                });
            }

            /// <summary>
            /// Updates the height of the contained control if it exists. Necessary to ensure that the contained control doesn't get created prematurely.
            /// </summary>
            public async Task UpdateHeightAsync(CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                Control objControl = _control;
                if (objControl != null)
                {
                    await objControl.DoThreadSafeAsync(x =>
                    {
                        int intParentControlHeight = _parent.ListItemControlHeight;
                        if (x.AutoSize)
                        {
                            if (x.MinimumSize.Height > intParentControlHeight)
                                x.MinimumSize = new Size(x.MinimumSize.Width, intParentControlHeight);
                            if (x.MaximumSize.Height != intParentControlHeight)
                                x.MaximumSize = new Size(x.MaximumSize.Width, intParentControlHeight);
                            if (x.MinimumSize.Height < intParentControlHeight)
                                x.MinimumSize = new Size(x.MinimumSize.Width, intParentControlHeight);
                        }
                        else
                        {
                            x.Height = intParentControlHeight;
                        }
                    }, token: token).ConfigureAwait(false);
                }
            }

            private Control CreateControl(bool blnAddControlAfterCreation = true, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                Control objNewControl = _parent.DoThreadSafeFunc((x, t) => x._funcCreateControlWithCancel != null ? x._funcCreateControlWithCancel(Item, t) : x._funcCreateControl(Item), token);
                Control objOldControl = Interlocked.CompareExchange(ref _control, objNewControl, null);
                if (objOldControl != null)
                {
                    objNewControl.DoThreadSafe(x => x.Dispose(), token);
                    objNewControl = objOldControl;
                }
                int intHeight = objNewControl.DoThreadSafeFunc(x => x.PreferredSize.Height, token);
                objNewControl.DoThreadSafe(x =>
                {
                    x.SuspendLayout();
                    try
                    {
                        x.Visible = false;
                        intHeight = Math.Max(_parent.ListItemControlHeight, intHeight);
                        int intWidth = _parent.DisplayPanel.DoThreadSafeFunc(y => y.Width);
                        if (x.AutoSize)
                        {
                            x.MinimumSize = new Size(intWidth, intHeight);
                            x.MaximumSize = new Size(intWidth, intHeight);
                        }
                        else
                        {
                            x.Width = intWidth;
                            x.Height = intHeight;
                        }
                    }
                    finally
                    {
                        x.ResumeLayout();
                    }
                }, token);
                _parent.ListItemControlHeight = intHeight;
                if (blnAddControlAfterCreation)
                    _parent.DisplayPanel.DoThreadSafe(x => x.Controls.Add(objNewControl), token);
                return objNewControl;
            }

            private async Task<Control> CreateControlAsync(bool blnAddControlAfterCreation = true, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                Control objNewControl = await _parent.DoThreadSafeFuncAsync((x, t) => x._funcCreateControlWithCancel != null ? x._funcCreateControlWithCancel(Item, t) : x._funcCreateControl(Item), token: token).ConfigureAwait(false);
                Control objOldControl = Interlocked.CompareExchange(ref _control, objNewControl, null);
                if (objOldControl != null)
                {
                    await objNewControl.DoThreadSafeAsync(x => x.Dispose(), token: token).ConfigureAwait(false);
                    objNewControl = objOldControl;
                }
                int intHeight = await objNewControl.DoThreadSafeFuncAsync(x => x.PreferredSize.Height, token: token).ConfigureAwait(false);
                await objNewControl.DoThreadSafeAsync((x, t) =>
                {
                    x.SuspendLayout();
                    try
                    {
                        x.Visible = false;
                        intHeight = Math.Max(_parent.ListItemControlHeight, intHeight);
                        int intWidth = _parent.DisplayPanel.DoThreadSafeFunc(y => y.Width, t);
                        if (x.AutoSize)
                        {
                            x.MinimumSize = new Size(intWidth, intHeight);
                            x.MaximumSize = new Size(intWidth, intHeight);
                        }
                        else
                        {
                            x.Width = intWidth;
                            x.Height = intHeight;
                        }
                    }
                    finally
                    {
                        x.ResumeLayout();
                    }
                }, token: token).ConfigureAwait(false);
                await _parent.SetListItemControlHeightAsync(intHeight, token).ConfigureAwait(false);
                if (blnAddControlAfterCreation)
                    await _parent.DisplayPanel.DoThreadSafeAsync(x => x.Controls.Add(objNewControl), token: token).ConfigureAwait(false);
                return objNewControl;
            }

            public void RefreshVisible(CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                _visible = _parent.DoThreadSafeFunc(x => x._visibleFilter(Item), token);
                if (!_visible.Value)
                {
                    _control?.DoThreadSafe(x => x.Visible = false, token);
                }
            }

            public async Task RefreshVisibleAsync(CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                _visible = await _parent._visibleFilterAsync(Item, token).ConfigureAwait(false);
                if (!_visible.Value)
                {
                    Control objControl = _control;
                    if (objControl != null)
                    {
                        await objControl.DoThreadSafeAsync(x => x.Visible = false, token: token).ConfigureAwait(false);
                    }
                }
            }

            public void Reset()
            {
                _visible = null;
                _control?.DoThreadSafe(x =>
                {
                    x.Visible = false;
                    x.Location = new Point(0, 0);
                    int intWidth = _parent.DisplayPanel.DoThreadSafeFunc(y => y.Width);
                    int intHeight = _parent.ListItemControlHeight;
                    if (x.AutoSize)
                    {
                        x.MinimumSize = new Size(intWidth, intHeight);
                        x.MaximumSize = new Size(intWidth, intHeight);
                    }
                    else
                    {
                        x.Width = intWidth;
                        x.Height = intHeight;
                    }
                });
            }

            public async Task ResetAsync(CancellationToken token = default)
            {
                _visible = null;
                Control objControl = _control;
                if (objControl != null)
                {
                    await objControl.DoThreadSafeAsync((x, t) =>
                    {
                        x.Visible = false;
                        x.Location = new Point(0, 0);
                        int intWidth = _parent.DisplayPanel.DoThreadSafeFunc(y => y.Width, t);
                        int intHeight = _parent.ListItemControlHeight;
                        if (x.AutoSize)
                        {
                            x.MinimumSize = new Size(intWidth, intHeight);
                            x.MaximumSize = new Size(intWidth, intHeight);
                        }
                        else
                        {
                            x.Width = intWidth;
                            x.Height = intHeight;
                        }
                    }, token: token).ConfigureAwait(false);
                }
            }

            public void Cleanup()
            {
                Control objControl = Interlocked.Exchange(ref _control, null);
                if (objControl != null)
                {
                    if (Item is INotifyPropertyChangedAsync objItem)
                    {
                        if (objItem is IHasLockObject objHasLock)
                        {
                            try
                            {
                                using (objHasLock.LockObject.EnterWriteLock())
                                    objItem.PropertyChangedAsync -= item_ChangedEventAsync;
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem.PropertyChangedAsync -= item_ChangedEventAsync;
                    }
                    else if (Item is INotifyPropertyChanged objItem2)
                    {
                        if (objItem2 is IHasLockObject objHasLock)
                        {
                            try
                            {
                                using (objHasLock.LockObject.EnterWriteLock())
                                    objItem2.PropertyChanged -= item_ChangedEvent;
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem2.PropertyChanged -= item_ChangedEvent;
                    }
                    _parent.DisplayPanel.DoThreadSafe(x => x.Controls.Remove(objControl));
                    objControl.DoThreadSafe(x => x.Dispose());
                }
            }

            public async Task CleanupAsync(CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                Control objControl = Interlocked.Exchange(ref _control, null);
                if (objControl != null)
                {
                    if (Item is INotifyPropertyChangedAsync objItem)
                    {
                        if (objItem is IHasLockObject objHasLock)
                        {
                            try
                            {
                                IAsyncDisposable objLocker = await objHasLock.LockObject.EnterWriteLockAsync(token)
                                    .ConfigureAwait(false);
                                try
                                {
                                    token.ThrowIfCancellationRequested();
                                    objItem.PropertyChangedAsync -= item_ChangedEventAsync;
                                }
                                finally
                                {
                                    await objLocker.DisposeAsync().ConfigureAwait(false);
                                }
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem.PropertyChangedAsync -= item_ChangedEventAsync;
                    }
                    else if (Item is INotifyPropertyChanged objItem2)
                    {
                        if (objItem2 is IHasLockObject objHasLock)
                        {
                            try
                            {
                                IAsyncDisposable objLocker = await objHasLock.LockObject.EnterWriteLockAsync(token)
                                    .ConfigureAwait(false);
                                try
                                {
                                    token.ThrowIfCancellationRequested();
                                    objItem2.PropertyChanged -= item_ChangedEvent;
                                }
                                finally
                                {
                                    await objLocker.DisposeAsync().ConfigureAwait(false);
                                }
                            }
                            catch (ObjectDisposedException)
                            {
                                // swallow this
                            }
                        }
                        else
                            objItem2.PropertyChanged -= item_ChangedEvent;
                    }

                    await _parent.DisplayPanel.DoThreadSafeAsync(x => x.Controls.Remove(objControl), token: token).ConfigureAwait(false);
                    await objControl.DoThreadSafeAsync(x => x.Dispose(), token: token).ConfigureAwait(false);
                }
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _control, null)?.DoThreadSafe(x => x.Dispose());
            }

            public async ValueTask DisposeAsync()
            {
                Control objControl = Interlocked.Exchange(ref _control, null);
                if (objControl != null)
                    await objControl.DoThreadSafeAsync(x => x.Dispose()).ConfigureAwait(false);
            }
        }

        private sealed class IndexComparer : IComparer<TType>
        {
            private readonly ConcurrentDictionary<TType, int> _dicIndeces = new ConcurrentDictionary<TType, int>();

            public int Compare(TType x, TType y)
            {
                if (x?.Equals(default(TType)) == false && _dicIndeces.TryGetValue(x, out int xindex))
                {
                    if (y?.Equals(default(TType)) == false && _dicIndeces.TryGetValue(y, out int yindex))
                    {
                        return xindex.CompareTo(yindex);
                    }

                    Utils.BreakIfDebug();
                    return 1;
                }

                Utils.BreakIfDebug();
                if (y?.Equals(default(TType)) == false && (x?.Equals(default(TType)) != false || _dicIndeces.ContainsKey(y)))
                    return -1;

                return 0;
            }

            public IndexComparer(IReadOnlyList<TType> list)
            {
                Reset(list);
            }

            public void Reset(IReadOnlyList<TType> source)
            {
                _dicIndeces.Clear();
                for (int i = 0; i < source.Count; i++)
                {
                    _dicIndeces.AddOrUpdate(source[i], i, (_, y) => i);
                }
            }

            public async Task ResetAsync(IAsyncReadOnlyList<TType> source, CancellationToken token = default)
            {
                token.ThrowIfCancellationRequested();
                _dicIndeces.Clear();
                for (int i = 0; i < await source.GetCountAsync(token).ConfigureAwait(false); i++)
                {
                    _dicIndeces.AddOrUpdate(await source.GetValueAtAsync(i, token).ConfigureAwait(false), i, (_, y) => i);
                }
            }
        }

        private static Task<int> DefaultCompareAsync(IComparer<TType> objComparer, TType x, TType y, CancellationToken token = default)
        {
            return token.IsCancellationRequested
                ? Task.FromCanceled<int>(token)
                : Task.FromResult(objComparer.Compare(x, y));
        }

        private static Task<bool> DefaultVisibleAsync(TType x, CancellationToken token = default)
        {
            return token.IsCancellationRequested ? Task.FromCanceled<bool>(token) : Task.FromResult(true);
        }

        private static Task<bool> DefaultVisibleAsync(Predicate<TType> predicate, TType x, CancellationToken token = default)
        {
            return token.IsCancellationRequested
                ? Task.FromCanceled<bool>(token)
                : Task.FromResult(predicate.Invoke(x));
        }

        private async void BindingListDisplay_DpiChangedAfterParent(object _, EventArgs e)
        {
            int intMaxControlHeight = 0;
            foreach (ControlWithMetaData objControl in _lstContentList)
            {
                intMaxControlHeight = Math.Max(await (await objControl.GetControlAsync().ConfigureAwait(false)).DoThreadSafeFuncAsync(x => x.PreferredSize.Height).ConfigureAwait(false), intMaxControlHeight);
            }

            await SetListItemControlHeightAsync(intMaxControlHeight).ConfigureAwait(false);
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            // Note: because we cannot unsubscribe old parents from events if/when we change parents, we do not want to have this automatically update
            // based on a subscription to our parent's ParentChanged (which we would need to be able to automatically update our parent form for nested controls)
            // We therefore need to use the hacky workaround of calling UpdateParentForToolTipControls() for parent forms/controls as appropriate
            this.UpdateParentForToolTipControls();
        }
    }
}
