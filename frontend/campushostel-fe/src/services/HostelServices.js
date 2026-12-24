let baseUrl = "/api/Properties";

export const getHostels = async (page, pageSize, signal) => {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
  const response = await fetch(`${baseUrl}?${query}`, { signal });

  if (!response.ok) {
    throw new Error("Failed to fetch hostels");
  }

  const data = await response.json(); // ✅ THIS is the real data
  return data;
};

export const getHostelById = async (id) => {
  const response = await fetch(`${baseUrl}/${id}`);

  if (!response.ok) {
    throw new Error("Failed to fetch hostels");
  }

  const data = await response.json(); // ✅ THIS is the real data
  console.log(data);
  return data;
};

export const getUnitsByPropertyId = async (id, page, pageSize, signal) => {
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
  const response = await fetch(`${baseUrl}/${id}/Units?${query}`, { signal });
  if (!response.ok) {
    throw new Error("Failed to fetch hostels");
  }

  const data = await response.json(); // ✅ THIS is the real data
  return data;
};

export const getUnitByIdPropertyById = async (propertyId, unitId) => {
  const response = await fetch(`${baseUrl}/${propertyId}/Units/${unitId}`); //
  if (!response.ok) {
    throw new Error("Failed to fetch hostels");
  }

  const data = await response.json(); // ✅ THIS is the real data
  console.log("Units", data);
  return data;
};
