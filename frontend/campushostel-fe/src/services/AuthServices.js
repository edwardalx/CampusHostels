let baseUrl = "/api/Accounts";

export const LoginApi = async ({ loginData }) => {
  const response = await fetch(`${baseUrl}/login`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify(loginData),
  });
  const data = await response.json();
  if (!response.ok) {
    throw data;
  }
  // New flow returns an OTP challenge; keep compatibility if a server still returns a token.
  if (data?.token) {
    storeAuthSession(data);
  }
  return data;
};

const storeAuthSession = (data) => {
  localStorage.setItem("token", data.token);
  localStorage.setItem("expires", JSON.stringify(data.expires));
  localStorage.setItem(
    "user",
    JSON.stringify({
      phone: data.phoneNumber,
      fname: data.firstName,
      tenantId: data.tenantId,
    }),
  );
};

export const VerifyLoginOtpApi = async ({ challengeId, code }) => {
  const response = await fetch(`${baseUrl}/verify-login-otp`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify({ challengeId, code }),
  });
  const data = await response.json();
  if (!response.ok) {
    throw data;
  }
  storeAuthSession(data);
  return data;
};

export const ResendLoginOtpApi = async ({ challengeId }) => {
  const response = await fetch(`${baseUrl}/resend-login-otp`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
    },
    body: JSON.stringify({ challengeId }),
  });
  const data = await response.json();
  if (!response.ok) {
    throw data;
  }
  return data;
};

export const LogoutApi = () => {
  const token = localStorage.getItem("token");
  localStorage.removeItem("token");
  localStorage.removeItem("user");
  localStorage.removeItem("expires");

  if (!token) return Promise.resolve();

  return fetch(`${baseUrl}/logout`, {
    method: "POST",
    headers: { Authorization: `Bearer ${token}` },
    keepalive: true,
  })
    .then((response) => {
      if (!response.ok) {
        console.error(`Customer logout audit request failed with status ${response.status}`);
      }
    })
    .catch((error) => {
      console.error("Unable to send customer logout audit request", error);
    });
};

export const RegisterApi = async (regData) => {
  const response = await fetch(`${baseUrl}/register`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(regData),
  });

  const data = await response.json();

  if (!response.ok) {
    // 🔥 throw backend validation errors
    throw data;
  }
  localStorage.setItem("token", data.token);
  localStorage.setItem(
    "user",
    JSON.stringify({ phone: data.phoneNumber, fname: data.firstName }),
  );
  return data;
};

export const RegisterAjax = async (regData) => {
  const response = await fetch(`${baseUrl}/check-email-phone`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(regData),
  });

  const data = await response.json();

  if (!response.ok) {
    // 🔥 throw backend validation errors
    throw data;
  }
  return data;
};

export const likeProperty = async (payload) => {
  const token = localStorage.getItem("token");

  const response = await fetch(`${baseUrl}/liked-hostels/add?tenantId=${payload.tenantId}&hostelId=${payload.propertyId}`, {
    method: "POST",
    // body: JSON.stringify(payload),
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${token}`,
    },
  });

  const data = await response.json();
  if (!response.ok) {
    throw data;
  }

  return data;
};

export const unlikeProperty = async (payload) => {
  const token = localStorage.getItem("token");
  const response = await fetch(`${baseUrl}/liked-hostels/remove?tenantId=${payload.tenantId}&hostelId=${payload.propertyId}`, {
    method: "POST",
    // body: JSON.stringify(payload),
    headers: {
      "Content-Type": "application/json",
      Authorization: `Bearer ${token}`,
    },
  });

  const data = await response.json();
  if (!response.ok) {
    throw data;
  }

  return data;
};

export const getLikedHostels = async (tenantId) => {
  const response = await fetch(`${baseUrl}/liked-hostels?tenantId=${tenantId}`, {
    headers: { Authorization: `Bearer ${localStorage.getItem("token")}` },
  });
  const data = await response.json();
  console.log("Liked hostels", data);
  if (!response.ok) {
    throw data;
  }
  return data;
};
