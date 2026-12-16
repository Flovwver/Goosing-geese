#if PLUGIN_YG_2 && YandexGamesPlatform_yg && !GOOSING_GEESE_DISABLE_YANDEX
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GoosingGeese.Infrastructure;
using GoosingGeese.Profile;
using UnityEngine;
using YG;
#if Leaderboards_yg && Authorization_yg
using YG.Utils.LB;
#endif

namespace GoosingGeese.Platforms
{
    internal sealed class YandexGamePlatform : MonoBehaviour, IGamePlatform
    {
        private const string LeaderboardName = "goosingGeesePoints";
        private const string ReceiverName = "GoosingGeese.YandexPlatform";
#if Leaderboards_yg && Authorization_yg
        private const float LeaderboardReadInterval = 16f;
        private const float LeaderboardResponseTimeout = 8f;
        private const float MaximumRetryBaseDelay = 240f;
        private const float RetryJitterFraction = 0.25f;
        private const float ScoreResponseTimeout = 30f;
#endif
        private bool _isReadyReported;
#if Leaderboards_yg && Authorization_yg
        private string _localPlayerId;
        private string _requestedAccountId;
        private readonly Dictionary<string, int> _pendingScores = new Dictionary<string, int>();
        private readonly System.Random _retryRandom = new System.Random(Guid.NewGuid().GetHashCode());
        private string _scoreAttemptId;
        private string _scoreAttemptAccount;
        private int _scoreAttemptValue;
        private float _scoreAttemptDeadline;
        private float _nextLeaderboardRead;
        private float _retryBaseDelay = LeaderboardReadInterval;
        private float _leaderboardResponseDeadline;
        private float _leaderboardViewDeadline;
        private bool _needsLeaderboard;
        private Action<List<LeaderboardEntry>> _onLeaderboardLoaded;
#endif

        public string Language
        {
            get
            {
#if Localization_yg
                if (HasPlatformSdk && YG2.isSDKEnabled && string.IsNullOrEmpty(YG2.lang) == false)
                    return YG2.lang == "ru" ? "ru" : "en";

                return null;
#else
                return null;
#endif
            }
        }

        public string ProfileScope
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return GoosingGeese_YandexReadProfile(0);
#else
                return null;
#endif
            }
        }

        private static bool HasPlatformSdk
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return GoosingGeese_YandexHasSdk() != 0;
#else
                return true;
#endif
            }
        }

        private void OnDestroy()
        {
#if Leaderboards_yg && Authorization_yg
            YG2.onGetLeaderboard -= OnLeaderboardLoaded;
#endif
        }

        public string ReadCloudProfile()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return GoosingGeese_YandexReadProfile(1);
#else
            return null;
#endif
        }

        public void ReportGameplay(bool isReady, bool isActive)
        {
#if Leaderboards_yg && Authorization_yg
            if (_scoreAttemptId != null && Time.realtimeSinceStartup >= _scoreAttemptDeadline)
            {
                _scoreAttemptId = null;
                DelayLeaderboardRetry();
            }

            if (_leaderboardResponseDeadline > 0f && Time.realtimeSinceStartup >= _leaderboardResponseDeadline)
                FailLeaderboardRead();

            if (_onLeaderboardLoaded != null && Time.realtimeSinceStartup >= _leaderboardViewDeadline)
            {
                Action<List<LeaderboardEntry>> onLoaded = _onLeaderboardLoaded;
                _onLeaderboardLoaded = null;
                onLoaded(null);
            }

            TryRequestLeaderboard();
#endif

            if (HasPlatformSdk == false || YG2.isSDKEnabled == false)
                return;

            if (isReady && _isReadyReported == false)
            {
                YG2.GameReadyAPI();
                _isReadyReported = true;
            }

            bool shouldPlay = isReady && isActive && YG2.isFocusWindowGame && YG2.isPauseGame == false && YG2.nowAdsShow == false;

            if (shouldPlay)
                YG2.GameplayStart();
            else
                YG2.GameplayStop();
        }

#if Leaderboards_yg && Authorization_yg
        [UnityEngine.Scripting.Preserve]
        public void ReceiveScoreResult(string result)
        {
            if (_scoreAttemptId == null || string.IsNullOrEmpty(result) || result.Substring(1) != _scoreAttemptId)
                return;

            _scoreAttemptId = null;

            if (result[0] == '1')
                AcknowledgeScore(_scoreAttemptAccount, _scoreAttemptValue);
            else
                DelayLeaderboardRetry();
        }
#endif

        public void RequestLeaderboard(string localPlayerId, Action<List<LeaderboardEntry>> onLoaded)
        {
#if Leaderboards_yg && Authorization_yg
            if (HasPlatformSdk == false || YG2.infoYG.Leaderboards.enable == false)
            {
                onLoaded?.Invoke(null);
                return;
            }

            float now = Time.realtimeSinceStartup;

            if (_retryBaseDelay > LeaderboardReadInterval && now < _nextLeaderboardRead && _leaderboardResponseDeadline == 0f)
            {
                onLoaded?.Invoke(null);
                return;
            }

            _localPlayerId = localPlayerId;
            _onLeaderboardLoaded = onLoaded;
            _leaderboardViewDeadline = (_leaderboardResponseDeadline > 0f ? _leaderboardResponseDeadline : Math.Max(now, _nextLeaderboardRead) + LeaderboardResponseTimeout);
            _needsLeaderboard = true;
            TryRequestLeaderboard();
#else
            onLoaded?.Invoke(null);
#endif
        }

        public void SetLanguage(string language)
        {
#if Localization_yg
            if (HasPlatformSdk && YG2.isSDKEnabled)
                YG2.SwitchLanguage(language);
#endif
        }

        public void SubmitScore(int score)
        {
#if Leaderboards_yg && Authorization_yg
            if (CanWriteScore() == false || score <= 0)
                return;

            string account = YG2.player.id;
            _pendingScores.TryGetValue(account, out int pending);
            _pendingScores[account] = Math.Max(pending, score);
            TryRequestLeaderboard();
#endif
        }

        public void WriteCloudProfile(string json)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            GoosingGeese_YandexWriteProfile(json);
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            var receiver = new GameObject(ReceiverName);
            DontDestroyOnLoad(receiver);
            GamePlatform.Register(receiver.AddComponent<YandexGamePlatform>());
        }

#if Leaderboards_yg && Authorization_yg
        private static bool CanWriteScore()
        {
            return HasPlatformSdk && YG2.isSDKEnabled && YG2.infoYG.Leaderboards.enable
                && YG2.player.auth && string.IsNullOrEmpty(YG2.player.id) == false
                && (YG2.infoYG.Leaderboards.saveScoreAnonymousPlayers || YG2.player.name != InfoYG.ANONYMOUS);
        }

        private void TryRequestLeaderboard()
        {
            if (YG2.isSDKEnabled == false || _leaderboardResponseDeadline > 0f || Time.realtimeSinceStartup < _nextLeaderboardRead)
                return;

            bool hasScore = _scoreAttemptId == null && CanWriteScore() && _pendingScores.ContainsKey(YG2.player.id);

            if (_needsLeaderboard == false && hasScore == false)
                return;

            _needsLeaderboard = false;
            _nextLeaderboardRead = Time.realtimeSinceStartup + LeaderboardReadInterval;
            _leaderboardResponseDeadline = Time.realtimeSinceStartup + LeaderboardResponseTimeout;
            _requestedAccountId = YG2.player.id;
            YG2.onGetLeaderboard -= OnLeaderboardLoaded;
            YG2.onGetLeaderboard += OnLeaderboardLoaded;
            YG2.GetLeaderboard(LeaderboardName, 5, 1);
        }

        private void OnLeaderboardLoaded(LBData data)
        {
            if (data == null || data.technoName != LeaderboardName || YG2.player.id != _requestedAccountId)
                return;

            if (data.players == null || (data.players.Length == 1 && data.players[0].rank <= 0))
            {
                FailLeaderboardRead();
                return;
            }

            int previousScore = data.currentPlayer?.score ?? 0;
            var entries = new List<LeaderboardEntry>();

            foreach (LBPlayerData player in data.players)
            {
                bool isCurrentPlayer = YG2.player.auth && player.uniqueID == _requestedAccountId;

                if (isCurrentPlayer)
                    previousScore = Math.Max(previousScore, player.score);

                entries.Add(new LeaderboardEntry
                {
                    PlayerId = isCurrentPlayer ? _localPlayerId : "",
                    Name = string.IsNullOrWhiteSpace(player.name) ? "—" : player.name,
                    Score = player.score,
                    Rank = player.rank
                });
            }

            bool hasPendingScore = _pendingScores.TryGetValue(_requestedAccountId ?? "", out int pending);

            if (_scoreAttemptId == null)
            {
                if (hasPendingScore == false)
                    _retryBaseDelay = LeaderboardReadInterval;
                else if (CanWriteScore())
                {
                    if (pending <= previousScore)
                        AcknowledgeScore(_requestedAccountId, pending);
                    else
                        StartScoreWrite(_requestedAccountId, pending);
                }
            }

            CompleteLeaderboardRequest(entries);
        }

        private void AcknowledgeScore(string account, int score)
        {
            _retryBaseDelay = LeaderboardReadInterval;

            if (_pendingScores.TryGetValue(account, out int pending) && pending <= score)
                _pendingScores.Remove(account);
        }

        private void DelayLeaderboardRetry()
        {
            float delay = _retryBaseDelay * (1f + (float)_retryRandom.NextDouble() * RetryJitterFraction);
            _nextLeaderboardRead = Math.Max(_nextLeaderboardRead, Time.realtimeSinceStartup + delay);
            _retryBaseDelay = Math.Min(MaximumRetryBaseDelay, _retryBaseDelay * 2f);
        }

        private void FailLeaderboardRead()
        {
            DelayLeaderboardRetry();
            CompleteLeaderboardRequest(null);
        }

        private void StartScoreWrite(string account, int score)
        {
            _scoreAttemptId = Guid.NewGuid().ToString("N");
            _scoreAttemptAccount = account;
            _scoreAttemptValue = score;
            _scoreAttemptDeadline = Time.realtimeSinceStartup + ScoreResponseTimeout;

#if UNITY_WEBGL && !UNITY_EDITOR
            GoosingGeese_YandexSubmitScore(LeaderboardName, score, _scoreAttemptId);
#else
            ReceiveScoreResult("1" + _scoreAttemptId);
#endif
        }

        private void CompleteLeaderboardRequest(List<LeaderboardEntry> entries)
        {
            YG2.onGetLeaderboard -= OnLeaderboardLoaded;
            _leaderboardResponseDeadline = 0f;
            Action<List<LeaderboardEntry>> onLoaded = _onLeaderboardLoaded;
            _onLeaderboardLoaded = null;
            onLoaded?.Invoke(entries);
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
#if Leaderboards_yg && Authorization_yg
        [DllImport("__Internal")]
        private static extern void GoosingGeese_YandexSubmitScore(string board, int score, string attempt);
#endif

        [DllImport("__Internal")]
        private static extern int GoosingGeese_YandexHasSdk();

        [DllImport("__Internal")]
        private static extern string GoosingGeese_YandexReadProfile(int readSnapshot);

        [DllImport("__Internal")]
        private static extern void GoosingGeese_YandexWriteProfile(string json);

#endif
    }
}
#endif
