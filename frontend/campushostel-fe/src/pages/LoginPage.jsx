import React, { useEffect, useState } from "react";
import { Eye, EyeOff } from "lucide-react";
import { Link, useNavigate } from "react-router-dom";
import { FcGoogle } from "react-icons/fc";
import { LoadingSpinner } from "../components/SkeletonCard";
import { LoginApi, VerifyLoginOtpApi, ResendLoginOtpApi } from "../services/AuthServices";
import { GoogleAuthWithIdToken } from "../services/GoogleAuthService";
import ErrorBoundary from "../components/ErrorBoundary";
import GoogleLoginButton from "../components/GoogleLoginButton";
import SocialButton, { FacebookIcon } from "../components/SocialButton";

export default function LoginPage() {
  const [loading, setLoading] = useState(false);
  const [step, setStep] = useState("credentials");
  const [email_phoneNumber, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [errorMsg, setErrorMsg] = useState({
    email: "",
    password: "",
    general: "",
    otp: "",
  });
  const [notice, setNotice] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [challenge, setChallenge] = useState(null);
  const [otpCode, setOtpCode] = useState("");
  const [resendSeconds, setResendSeconds] = useState(0);
  const navigate = useNavigate();
  useEffect(() => {
    localStorage.removeItem("token");
    localStorage.removeItem("user");
  }, []);
  useEffect(() => {
    if (step !== "otp" || resendSeconds <= 0) return;
    const timer = setTimeout(() => setResendSeconds((seconds) => Math.max(0, seconds - 1)), 1000);
    return () => clearTimeout(timer);
  }, [step, resendSeconds]);

  const resetErrors = () => setErrorMsg({ email: "", password: "", general: "", otp: "" });

  const handleLogin = async (e) => {
    e.preventDefault();
    const email = email_phoneNumber.includes("@") ? email_phoneNumber : "";
    const phoneNumber = !email_phoneNumber.includes("@") ? email_phoneNumber : "";
    const loginData = { email, phoneNumber, password };
    setLoading(true);
    resetErrors();
    setNotice("");
    try {
      const result = await LoginApi({ loginData });
      if (result?.token) {
        setEmail("");
        setPassword("");
        navigate("/");
        return;
      }
      if (result?.challengeId) {
        setChallenge(result);
        setOtpCode("");
        setResendSeconds(result.resendAvailableInSeconds ?? 60);
        setPassword("");
        setStep("otp");
      } else {
        setErrorMsg((prev) => ({
          ...prev,
          general: "Unexpected response from the server. Please try again.",
        }));
      }
    } catch (error) {
      if (error?.error?.includes("password")) {
        setErrorMsg((prev) => ({
          ...prev,
          password: error.error,
        }));
      } else {
        setErrorMsg((prev) => ({
          ...prev,
          general:
            error?.error ||
            "Login failed. Please check your credentials and try again.",
        }));
      }
    } finally {
      setLoading(false);
    }
  };

  const handleVerifyOtp = async (e) => {
    e.preventDefault();
    if (!/^\d{4}$/.test(otpCode)) {
      setErrorMsg((prev) => ({ ...prev, otp: "Enter the 4-digit code from your email." }));
      return;
    }
    setLoading(true);
    resetErrors();
    setNotice("");
    try {
      await VerifyLoginOtpApi({ challengeId: challenge.challengeId, code: otpCode });
      setEmail("");
      setPassword("");
      setOtpCode("");
      navigate("/");
    } catch (error) {
      setErrorMsg((prev) => ({
        ...prev,
        otp: error?.error || "Invalid or expired verification code. Please try again.",
      }));
    } finally {
      setLoading(false);
    }
  };

  const handleResendOtp = async () => {
    if (!challenge || resendSeconds > 0) return;
    setLoading(true);
    resetErrors();
    setNotice("");
    try {
      const result = await ResendLoginOtpApi({ challengeId: challenge.challengeId });
      setChallenge(result);
      setOtpCode("");
      setResendSeconds(result.resendAvailableInSeconds ?? 60);
      setNotice("We sent a new verification code to your email.");
    } catch (error) {
      if (error?.retryAfterSeconds) setResendSeconds(error.retryAfterSeconds);
      setErrorMsg((prev) => ({
        ...prev,
        general: error?.error || "Unable to resend the code. Please try again.",
      }));
    } finally {
      setLoading(false);
    }
  };

  const handleBackToLogin = () => {
    setStep("credentials");
    setChallenge(null);
    setOtpCode("");
    setResendSeconds(0);
    setPassword("");
    setNotice("");
    resetErrors();
  };

  const handleGoogleSuccess = async (idToken) => {
    try {
      await GoogleAuthWithIdToken(idToken);
      navigate("/");
    } catch (error) {
      setErrorMsg({ general: error.message });
    }
  };
  const handleGoogleError = () => {
    setErrorMsg({ general: "Google sign-in failed. Please try again." });
  };
  const handleFacebookLogin = () => {
    setErrorMsg({ general: "Facebook login failed. Please try a different method." });
  };
  if (loading) {
    return (
      <div>
        <LoadingSpinner />
      </div>
    );
  }

  return (
    <div className="flex min-h-[100svh]">
      {/* Image panel (large screens only) */}
      <div className="relative hidden lg:block lg:w-1/2">
        <img
          src="https://images.unsplash.com/photo-1493857671505-72967e2e2760?w=1200&h=1400&fit=crop"
          alt="Cozy hostel common area"
          className="h-full w-full object-cover"
        />
        <div className="absolute inset-0 bg-gradient-to-t from-ink/70 via-ink/20 to-transparent"></div>
        <p className="absolute right-12 bottom-12 left-12 text-3xl font-extrabold text-white">
          Your next home, a few taps away.
        </p>
      </div>

      {/* Form */}
      <div className="flex w-full flex-col bg-gradient-to-b from-ink via-slate-900 to-teal-950 px-5 pt-[calc(1.5rem+env(safe-area-inset-top))] pb-[calc(2rem+env(safe-area-inset-bottom))] lg:w-1/2 lg:items-center lg:justify-center lg:px-12">
        <div className="mx-auto flex w-full max-w-md flex-1 flex-col lg:flex-none">
          <div className="mb-10 flex items-center justify-between">
            <Link to="/" aria-label="Rentin home" className="text-2xl font-extrabold tracking-tight text-white">
              Rent<span className="text-primary-orange">in</span>
            </Link>
            <Link to="/register" className="rounded-full bg-white/10 px-4 py-2 text-sm font-semibold text-white hover:bg-white/20">
              Sign up
            </Link>
          </div>

          {step === "otp" ? (
            <>
              <h1 className="text-4xl font-extrabold tracking-tight text-white">Check your email</h1>
              <p className="mt-2 mb-8 text-base text-slate-300">
                We sent a 4-digit code to{" "}
                <span className="font-semibold text-white">{challenge?.maskedEmail}</span>. It expires in{" "}
                {Math.max(1, Math.ceil((challenge?.expiresInSeconds ?? 300) / 60))} minutes.
              </p>
            </>
          ) : (
            <>
              <h1 className="text-4xl font-extrabold tracking-tight text-white">Welcome back</h1>
              <p className="mt-2 mb-8 text-base text-slate-300">Log in to manage your stay.</p>
            </>
          )}

          {notice && (
            <p role="status" className="mb-5 rounded-2xl bg-emerald-500/15 px-4 py-3 text-sm text-emerald-200">
              {notice}
            </p>
          )}

          {step === "otp" ? (
            <form onSubmit={handleVerifyOtp} className="flex flex-col gap-5" noValidate>
              {errorMsg.general && (
                <p role="alert" className="rounded-2xl bg-red-500/15 px-4 py-3 text-sm text-red-200">
                  {errorMsg.general}
                </p>
              )}

              <div>
                <label htmlFor="otp" className="mb-2 block text-sm font-semibold text-slate-200">
                  Verification code
                </label>
                <input
                  type="text"
                  id="otp"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  maxLength={4}
                  value={otpCode}
                  onChange={(e) => setOtpCode(e.target.value.replace(/\D/g, "").slice(0, 4))}
                  placeholder="••••"
                  className="h-16 w-full rounded-2xl border border-white/15 bg-white/10 px-4 text-center text-3xl font-bold tracking-[0.5em] text-white placeholder:text-slate-500 focus:border-teal-300 focus:ring-4 focus:ring-teal-400/20 focus:outline-none"
                />
                {errorMsg.otp && (
                  <p role="alert" className="mt-2 text-sm text-red-300">{errorMsg.otp}</p>
                )}
              </div>

              <button
                type="submit"
                className="mt-1 h-14 w-full rounded-full bg-white text-base font-bold text-ink transition-transform hover:bg-slate-100 active:scale-[0.98]"
              >
                Verify code
              </button>

              <div className="flex items-center justify-between gap-4 text-sm">
                <button
                  type="button"
                  onClick={handleBackToLogin}
                  className="font-semibold text-slate-300 hover:text-white"
                >
                  Use another account
                </button>
                <button
                  type="button"
                  onClick={handleResendOtp}
                  disabled={resendSeconds > 0}
                  className="font-semibold text-teal-300 hover:underline disabled:cursor-not-allowed disabled:text-slate-500 disabled:no-underline"
                >
                  {resendSeconds > 0 ? `Resend code in ${resendSeconds}s` : "Resend code"}
                </button>
              </div>
            </form>
          ) : (
            <form onSubmit={handleLogin} className="flex flex-col gap-5" noValidate>
              {errorMsg.general && (
                <p role="alert" className="rounded-2xl bg-red-500/15 px-4 py-3 text-sm text-red-200">
                  {errorMsg.general}
                </p>
              )}

              <div>
                <label htmlFor="email" className="mb-2 block text-sm font-semibold text-slate-200">
                  Email or phone number
                </label>
                <input
                  type="text"
                  id="email"
                  autoComplete="username"
                  inputMode="email"
                  value={email_phoneNumber}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="you@email.com or +233 12 345 6789"
                  className="h-14 w-full rounded-2xl border border-white/15 bg-white/10 px-4 text-white placeholder:text-slate-400 focus:border-teal-300 focus:ring-4 focus:ring-teal-400/20 focus:outline-none"
                />
              </div>

              <div>
                <label htmlFor="password" className="mb-2 block text-sm font-semibold text-slate-200">
                  Password
                </label>
                <div className="relative">
                  <input
                    type={showPassword ? "text" : "password"}
                    id="password"
                    autoComplete="current-password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="Enter your password"
                    className="h-14 w-full rounded-2xl border border-white/15 bg-white/10 pr-14 pl-4 text-white placeholder:text-slate-400 focus:border-teal-300 focus:ring-4 focus:ring-teal-400/20 focus:outline-none"
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword(!showPassword)}
                    aria-label={showPassword ? "Hide password" : "Show password"}
                    className="absolute top-1/2 right-2 grid h-11 w-11 -translate-y-1/2 place-items-center rounded-full text-slate-300 hover:text-white"
                  >
                    {showPassword ? <EyeOff className="h-5 w-5" /> : <Eye className="h-5 w-5" />}
                  </button>
                </div>
                {errorMsg.password && (
                  <p role="alert" className="mt-2 text-sm text-red-300">{errorMsg.password}</p>
                )}
                <div className="mt-3 text-right">
                  <Link to="/request/password-reset" className="text-sm font-semibold text-teal-300 hover:underline">
                    Forgot password?
                  </Link>
                </div>
              </div>

              <button
                type="submit"
                className="mt-1 h-14 w-full rounded-full bg-white text-base font-bold text-ink transition-transform hover:bg-slate-100 active:scale-[0.98]"
              >
                Log in
              </button>
            </form>
          )}

          {step !== "otp" && (
            <>
              <div className="my-8 flex items-center gap-4">
                <div className="h-px flex-1 bg-white/15"></div>
                <span className="text-xs font-semibold tracking-widest text-slate-400">OR</span>
                <div className="h-px flex-1 bg-white/15"></div>
              </div>

              <div className="flex flex-col gap-3">
                <ErrorBoundary
                  fallback={
                    <SocialButton disabled title="Google sign-in is unavailable right now" icon={<FcGoogle className="h-5 w-5" />}>
                      Google sign-in unavailable
                    </SocialButton>
                  }
                >
                  <GoogleLoginButton
                    onSuccess={handleGoogleSuccess}
                    onError={handleGoogleError}
                    text="continue_with"
                  />
                </ErrorBoundary>

                <SocialButton onClick={handleFacebookLogin} icon={<FacebookIcon />}>
                  Continue with Facebook
                </SocialButton>
              </div>
            </>
          )}

          <p className="mt-auto pt-10 text-center text-sm text-slate-400">
            New here?{" "}
            <Link to="/register" className="font-semibold text-teal-300 hover:underline">
              Create an account
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
}
