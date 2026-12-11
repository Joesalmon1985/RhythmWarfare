using System;
using System.IO;

namespace Catan.Training
{
    /// <summary>
    /// A small actor-critic MLP: observation (mostly zero floats) → ReLU(H1) → ReLU(H2) → one logit per legal
    /// action, plus a value head (estimated chance of winning). Each legal action's logit is
    /// Bp[id] + Wp[id]·h + q·phi(action), where q = Wq·h + Bq are state-dependent weights for the action's
    /// features (<see cref="ActionFeatures"/>). Only the logits of legal actions are ever computed. Plain scalar loops in a fixed order, so results are bit-identical on .NET and Unity's Mono.
    /// </summary>
    public sealed class PolicyNetwork
    {
        public readonly int In, H1, H2, Actions, K;
        // Layouts: W1[i*H1 + j] (row per input, so sparse inputs add rows), W2[i*H2 + j],
        // Wp[a*H2 + j] (row per action, so only legal rows are touched), Wv[j].
        public readonly float[] W1, B1, W2, B2, Wp, Bp, Wv, Wq, Bq;
        public float Bv;

        public const string Magic = "CATAN-NN 2";

        public PolicyNetwork(int inputs, int h1, int h2, int actions, int k = ActionFeatures.Count)
        {
            In = inputs; H1 = h1; H2 = h2; Actions = actions; K = k;
            Wq = new float[K * H2]; Bq = new float[K];
            W1 = new float[In * H1]; B1 = new float[H1];
            W2 = new float[H1 * H2]; B2 = new float[H2];
            Wp = new float[Actions * H2]; Bp = new float[Actions];
            Wv = new float[H2];
        }

        public static PolicyNetwork CreateDefault(ulong seed, int h1 = 256, int h2 = 256) =>
            Create(ObservationEncoder.Size, ActionCodec.Count, ActionFeatures.Count, seed, h1, h2);

        /// <summary>A freshly initialised network of any layout (used by the Outbreak and combined-game networks too).</summary>
        public static PolicyNetwork Create(int inputs, int actions, int k, ulong seed, int h1 = 256, int h2 = 256)
        {
            var net = new PolicyNetwork(inputs, h1, h2, actions, k);
            var rng = new Core.Rng(seed);
            Init(net.W1, net.In, rng);   // fan-in is the true input count; inputs are sparse 0/1-ish features
            Init(net.W2, net.H1, rng);
            Init(net.Wp, net.H2, rng, 0.1f);
            Init(net.Wv, net.H2, rng, 0.1f);
            Init(net.Wq, net.H2, rng, 0.1f);
            return net;
        }

        private static void Init(float[] w, int fanIn, Core.Rng rng, float scale = 1f)
        {
            // He-style uniform init.
            float limit = scale * (float)Math.Sqrt(6.0 / Math.Max(1, Math.Min(fanIn, 400)));
            for (int i = 0; i < w.Length; i++) w[i] = (float)(rng.NextDouble() * 2 - 1) * limit;
        }

        public int ParameterCount => W1.Length + B1.Length + W2.Length + B2.Length + Wp.Length + Bp.Length + Wv.Length + Wq.Length + Bq.Length + 1;

        /// <summary>All parameter arrays (Bv aside), in save order.</summary>
        public float[][] Arrays => new[] { W1, B1, W2, B2, Wp, Bp, Wv, Wq, Bq };

        /// <summary>Per-call scratch: activations kept for the backward pass.</summary>
        public sealed class Activations
        {
            public readonly float[] Z1, A1, Z2, A2, Q;
            public float Value;
            public Activations(PolicyNetwork n) { Z1 = new float[n.H1]; A1 = new float[n.H1]; Z2 = new float[n.H2]; A2 = new float[n.H2]; Q = new float[n.K]; }
        }

        /// <summary>
        /// Forward pass. <paramref name="idx"/>/<paramref name="val"/> are the non-zero inputs. Writes softmax
        /// probabilities over <paramref name="legal"/> into <paramref name="probs"/> (same order) and returns the value.
        /// <paramref name="phi"/> holds K action features per legal action (phi[k*K + f]).
        /// </summary>
        public float Forward(int[] idx, float[] val, int nnz, int[] legal, int legalCount, float[] phi, float[] probs, Activations act)
        {
            var z1 = act.Z1; var a1 = act.A1; var z2 = act.Z2; var a2 = act.A2;
            Array.Copy(B1, z1, H1);
            for (int k = 0; k < nnz; k++)
            {
                int row = idx[k] * H1; float x = val[k];
                for (int j = 0; j < H1; j++) z1[j] += x * W1[row + j];
            }
            for (int j = 0; j < H1; j++) a1[j] = z1[j] > 0 ? z1[j] : 0;
            Array.Copy(B2, z2, H2);
            for (int i = 0; i < H1; i++)
            {
                float x = a1[i];
                if (x == 0) continue;
                int row = i * H2;
                for (int j = 0; j < H2; j++) z2[j] += x * W2[row + j];
            }
            for (int j = 0; j < H2; j++) a2[j] = z2[j] > 0 ? z2[j] : 0;
            var q = act.Q;
            for (int f = 0; f < K; f++)
            {
                float s = Bq[f]; int row = f * H2;
                for (int j = 0; j < H2; j++) s += a2[j] * Wq[row + j];
                q[f] = s;
            }

            float max = float.NegativeInfinity;
            for (int k = 0; k < legalCount; k++)
            {
                int a = legal[k], row = a * H2;
                float s = Bp[a];
                for (int j = 0; j < H2; j++) s += a2[j] * Wp[row + j];
                int po = k * K;
                for (int f = 0; f < K; f++) s += q[f] * phi[po + f];
                probs[k] = s;
                if (s > max) max = s;
            }
            float sum = 0;
            for (int k = 0; k < legalCount; k++) { probs[k] = (float)Math.Exp(probs[k] - max); sum += probs[k]; }
            for (int k = 0; k < legalCount; k++) probs[k] /= sum;

            float v = Bv;
            for (int j = 0; j < H2; j++) v += a2[j] * Wv[j];
            act.Value = v;
            return v;
        }

        // ------------------------------------------------------------------ training support

        /// <summary>Gradient buffers with the same shapes as the network.</summary>
        public sealed class Gradients
        {
            public readonly float[] W1, B1, W2, B2, Wp, Bp, Wv, Wq, Bq;
            public float Bv;
            public readonly bool[] RowTouched;   // W1 rows with non-zero gradient (sparse inputs)
            internal readonly float[] D2, D1, DQ;
            public Gradients(PolicyNetwork n)
            {
                W1 = new float[n.W1.Length]; B1 = new float[n.H1]; W2 = new float[n.W2.Length]; B2 = new float[n.H2];
                Wp = new float[n.Wp.Length]; Bp = new float[n.Actions]; Wv = new float[n.H2];
                RowTouched = new bool[n.In]; D2 = new float[n.H2]; D1 = new float[n.H1];
                Wq = new float[n.Wq.Length]; Bq = new float[n.K]; DQ = new float[n.K];
            }

            public void Clear()
            {
                for (int i = 0; i < RowTouched.Length; i++)
                    if (RowTouched[i]) { Array.Clear(W1, i * B1.Length, B1.Length); RowTouched[i] = false; }
                Array.Clear(B1, 0, B1.Length); Array.Clear(W2, 0, W2.Length); Array.Clear(B2, 0, B2.Length);
                Array.Clear(Wp, 0, Wp.Length); Array.Clear(Bp, 0, Bp.Length); Array.Clear(Wv, 0, Wv.Length); Bv = 0;
                Array.Clear(Wq, 0, Wq.Length); Array.Clear(Bq, 0, Bq.Length);
            }

            /// <summary>Gradient arrays (Bv aside), matching <see cref="PolicyNetwork.Arrays"/>.</summary>
            public float[][] Arrays => new[] { W1, B1, W2, B2, Wp, Bp, Wv, Wq, Bq };

            /// <summary>this += other (used to reduce per-thread gradients).</summary>
            public void Add(Gradients o)
            {
                int h1 = B1.Length;
                for (int i = 0; i < RowTouched.Length; i++)
                    if (o.RowTouched[i])
                    {
                        RowTouched[i] = true;
                        int row = i * h1;
                        for (int j = 0; j < h1; j++) W1[row + j] += o.W1[row + j];
                    }
                AddArr(B1, o.B1); AddArr(W2, o.W2); AddArr(B2, o.B2); AddArr(Wp, o.Wp); AddArr(Bp, o.Bp); AddArr(Wv, o.Wv); AddArr(Wq, o.Wq); AddArr(Bq, o.Bq);
                Bv += o.Bv;
            }

            private static void AddArr(float[] a, float[] b) { for (int i = 0; i < a.Length; i++) a[i] += b[i]; }
        }

        /// <summary>
        /// Accumulate gradients for one sample, given dLoss/dlogit for each legal action and dLoss/dvalue.
        /// Requires the activations from the matching Forward call.
        /// </summary>
        public void Backward(int[] idx, float[] val, int nnz, int[] legal, int legalCount, float[] phi, float[] dLogits, float dValue,
                             Activations act, Gradients g)
        {
            var a1 = act.A1; var a2 = act.A2; var d2 = g.D2; var d1 = g.D1; var dq = g.DQ;
            Array.Clear(dq, 0, K);
            for (int j = 0; j < H2; j++) d2[j] = dValue * Wv[j];
            g.Bv += dValue;
            for (int j = 0; j < H2; j++) g.Wv[j] += dValue * a2[j];
            for (int k = 0; k < legalCount; k++)
            {
                float d = dLogits[k];
                if (d == 0) continue;
                int a = legal[k], row = a * H2;
                g.Bp[a] += d;
                for (int j = 0; j < H2; j++) { g.Wp[row + j] += d * a2[j]; d2[j] += d * Wp[row + j]; }
                int po = k * K;
                for (int f = 0; f < K; f++) dq[f] += d * phi[po + f];
            }
            for (int f = 0; f < K; f++)
            {
                float d = dq[f];
                if (d == 0) continue;
                g.Bq[f] += d;
                int row = f * H2;
                for (int j = 0; j < H2; j++) { g.Wq[row + j] += d * a2[j]; d2[j] += d * Wq[row + j]; }
            }
            for (int j = 0; j < H2; j++) if (act.Z2[j] <= 0) d2[j] = 0;
            for (int j = 0; j < H2; j++) g.B2[j] += d2[j];
            for (int i = 0; i < H1; i++)
            {
                float x = a1[i];
                int row = i * H2;
                float s = 0;
                for (int j = 0; j < H2; j++) { s += d2[j] * W2[row + j]; if (x != 0) g.W2[row + j] += x * d2[j]; }
                d1[i] = act.Z1[i] > 0 ? s : 0;
            }
            for (int j = 0; j < H1; j++) g.B1[j] += d1[j];
            for (int k = 0; k < nnz; k++)
            {
                int i = idx[k], row = i * H1; float x = val[k];
                g.RowTouched[i] = true;
                for (int j = 0; j < H1; j++) g.W1[row + j] += x * d1[j];
            }
        }

        // ------------------------------------------------------------------ save / load

        public void Save(string path)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(Magic); w.Write(In); w.Write(H1); w.Write(H2); w.Write(Actions); w.Write(K);
                foreach (var arr in Arrays) foreach (float f in arr) w.Write(f);
                w.Write(Bv);
            }
        }

        public static PolicyNetwork Load(string path) => Load(path, ObservationEncoder.Size, ActionCodec.Count, ActionFeatures.Count);

        /// <summary>Loads a network and checks it has the expected layout (inputs, action ids, action features).</summary>
        public static PolicyNetwork Load(string path, int expectIn, int expectActions, int expectK)
        {
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (r.ReadString() != Magic) throw new InvalidDataException("Not a network file: " + path);
                var n = new PolicyNetwork(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
                if (n.In != expectIn || n.Actions != expectActions || n.K != expectK)
                    throw new InvalidDataException("Network was trained for a different observation or action layout.");
                foreach (var arr in n.Arrays)
                    for (int i = 0; i < arr.Length; i++) arr[i] = r.ReadSingle();
                n.Bv = r.ReadSingle();
                return n;
            }
        }

        public PolicyNetwork Clone()
        {
            var n = new PolicyNetwork(In, H1, H2, Actions, K);
            var src = Arrays; var dst = n.Arrays;
            for (int i = 0; i < src.Length; i++) Array.Copy(src[i], dst[i], src[i].Length);
            n.Bv = Bv;
            return n;
        }
    }
}
