/**
 * HomePage Component
 *
 * Full-page composition of Header, HeroSection, SearchBar, HostelGrid, and Footer.
 * Includes mock data, state management, and responsive design.
 *
 * Features:
 * - Responsive layout (mobile, tablet, desktop)
 * - Mock hostel data for preview
 * - Search functionality (ready for API integration)
 * - Like/favorite toggle
 * - Loading and empty states
 * - Accessibility compliant
 */

import React, { useState, useEffect } from "react";
import { useNavigate } from "react-router-dom";
import { getHostels } from "../services/HostelServices";
import {
  getLikedHostels,
  likeProperty,
  unlikeProperty,
} from "../services/AuthServices";
import { HeroSection, HostelGrid, Footer } from "../components";
import { SkeletonCard } from "../components/SkeletonCard";
import { ReviewHostelPage } from "./ReviewHostelPage";
import { PrivateRoute } from "../components/ProtectedRoute";
import { Info } from "lucide-react";
import { AuthContext } from "../zu-store/AuthContextInstance";
import { useContext } from "react";
import Pagination from "../components/Pagination";
import useResponsivePageSize from "../hooks/useResponsivePageSize";

export default function HomePage() {
  const [hostels, setHostels] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [isEmpty, setIsEmpty] = useState(false);
  const [listError, setListError] = useState("");
  const [page, setPage] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [reloadKey, setReloadKey] = useState(0);
  const pageSize = useResponsivePageSize();
  const [selectedHostel, setSelectedHostel] = useState(
    JSON.parse(sessionStorage.getItem("storedHostelId")) || null,
  );
  const { storeUser, setStoreUser } = useContext(AuthContext);
  // Hydrate from sessionStorage at init time (not in a post-mount effect) so
  // there's no extra render just to restore a previously-open review modal.
  const [showReviewForm, setShowReviewForm] = React.useState(() => {
    const storedValue = sessionStorage.getItem("showReviewForm");
    return storedValue !== null ? storedValue === "true" : false;
  });
  const [userLikedHostels, setUserLikedHostels] = useState([]);
  const [likeStatus, setLikeStatus] = useState(false);
  const [errorMessage, setErrorMessage] = useState("");
  let links = ["Home", "About", "Contact"];
  const navigate = useNavigate();
  useEffect(() => {
    const controller = new AbortController();
    async function fetchHostels() {
      setIsLoading(true);
      setListError("");
      try {
        const response = await getHostels(page, pageSize, controller.signal);
        const items = Array.isArray(response) ? response : response.items ?? [];
        setHostels(items);
        setTotalCount(Array.isArray(response) ? items.length : response.totalCount ?? items.length);
        setIsEmpty(items.length === 0);
      } catch (error) {
        if (error.name !== "AbortError") {
          console.warn("Error fetching hostels:", error);
          setListError("We couldn’t load the hostels right now. Please try again.");
        }
      } finally {
        if (!controller.signal.aborted) setIsLoading(false);
      }
    }
    fetchHostels();
    localStorage.removeItem("tenancy");
    return () => controller.abort();
  }, [page, pageSize, reloadKey]);

  useEffect(() => {
    setPage(1);
  }, [pageSize]);

  useEffect(() => {
    sessionStorage.setItem("showReviewForm", showReviewForm);
  }, [showReviewForm]);

  useEffect(() => {
    async function fetchLikedHostels() {
      if (!storeUser?.tenantId) {
        setUserLikedHostels([]);
        return;
      }
      try {
        const likedHostels = await getLikedHostels(storeUser.tenantId);
        setUserLikedHostels(likedHostels.likedHostelIds);
      } catch (error) {
        console.error("Error fetching liked hostels:", error);
      }
    }

    fetchLikedHostels();
  }, [likeStatus, storeUser]);

  // Handle footer links
  const handleFooterLink = (link) => {
    if (link === "Home") {
      navigate(`/`);
    }
    if (link === "About") {
      navigate("/about");
    }
    if (link === "Contact") {
      navigate("/contact");
    }
  };
  const handleCloseReviewPage = () => {
    setShowReviewForm(false);
    setSelectedHostel(null);
    sessionStorage.clear();
  };
  const handleLike = async (hostel) => {
    if (!storeUser && likeStatus) {
      setErrorMessage("");
      setLikeStatus(false);
      return;
    }
    if (!storeUser && !likeStatus) {
      setErrorMessage("Please login to like a property.");
      console.warn("User not logged in. Cannot like hostel.");
      setLikeStatus(!likeStatus);
      return;
    }

    const payload = {
      propertyId: hostel.id,
      tenantId: storeUser.tenantId,
    };

    try {
      if (userLikedHostels.includes(hostel.id)) {
        await unlikeProperty(payload);
      } else {
        await likeProperty(payload);
      }

      setLikeStatus((prev) => !prev);
      setErrorMessage("");
    } catch (error) {
      console.error("Error updating like:", error);
    }
  };
  useEffect(() => {
    setStoreUser(
      localStorage.getItem("user")
        ? JSON.parse(localStorage.getItem("user"))
        : null,
    );
  }, [selectedHostel, setStoreUser, showReviewForm]);

  return (
    <div className="flex flex-1 flex-col bg-secondary-light-gray">
      <main className="flex-grow">
        <HeroSection
          eyebrow={storeUser?.fname ? `Hi ${storeUser.fname} 👋` : ""}
          title="Find your perfect student home"
          subtitle="Browse verified hostels and co-living spaces near campus."
        />

        <section id="available-properties" className="mx-auto max-w-7xl scroll-mt-24 px-4 py-8 sm:px-6 sm:py-14 lg:px-8">
          <div className="mb-5 flex items-end justify-between gap-3 sm:mb-8">
            <h2 className="text-xl font-extrabold tracking-tight text-ink sm:text-3xl">
              Available properties
            </h2>
            {!isLoading && (
              <span className="shrink-0 rounded-full bg-teal-50 px-3 py-1.5 text-xs font-bold text-primary-teal-dark sm:text-sm">
                {totalCount} {totalCount === 1 ? "listing" : "listings"}
              </span>
            )}
          </div>

          {listError && (
            <div role="alert" className="mb-5 rounded-2xl border border-rose-200 bg-rose-50 px-4 py-3 text-sm font-medium text-rose-700">
              {listError}
              <button
                type="button"
                onClick={() => setReloadKey((current) => current + 1)}
                className="ml-2 font-bold underline underline-offset-2"
              >
                Retry
              </button>
            </div>
          )}

          {!storeUser && errorMessage && (
            <div
              role="status"
              className="mb-5 flex items-center gap-2 rounded-2xl bg-amber-50 px-4 py-3 text-sm font-medium text-amber-700"
            >
              <Info size={18} className="shrink-0" />
              <p>{errorMessage}</p>
            </div>
          )}

          {!isLoading ? (
            <HostelGrid
              hostels={hostels}
              isLoading={isLoading}
              isEmpty={isEmpty && !listError}
              skeletonCount={pageSize}
              userLikedHostels={userLikedHostels}
              onCardAction={{
                onLike: (hostel) => {
                  handleLike(hostel);
                },
                onToggleReviewForm: (value, hostel) => {
                  setShowReviewForm(value);
                  setSelectedHostel(hostel);
                },
              }}
            />
          ) : (
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 sm:gap-5 lg:grid-cols-3 lg:gap-6 xl:grid-cols-4">
              {[...Array(pageSize)].map((_, i) => (
                <SkeletonCard key={i} />
              ))}
            </div>
          )}
          {!isLoading && !listError && !isEmpty && (
            <Pagination
              page={page}
              pageSize={pageSize}
              totalCount={totalCount}
              onPageChange={setPage}
              label={totalCount === 1 ? "hostel" : "hostels"}
            />
          )}
        </section>

        {showReviewForm && selectedHostel && (
          <div
            className="fixed inset-0 z-50 flex items-end justify-center bg-ink/60 backdrop-blur-sm sm:items-center sm:p-4"
            onClick={handleCloseReviewPage}
          >
            <div
              className="relative max-h-[92vh] w-full max-w-4xl animate-sheet-up overflow-y-auto rounded-t-[2rem] bg-white p-5 pb-[calc(1.25rem+env(safe-area-inset-bottom))] shadow-float sm:rounded-[2rem] sm:p-6"
              onClick={(e) => e.stopPropagation()}
            >
              <PrivateRoute>
                <ReviewHostelPage
                  hostel={selectedHostel}
                  onClose={handleCloseReviewPage}
                />
              </PrivateRoute>
            </div>
          </div>
        )}
      </main>

      <Footer
        links={links}
        onLinkClick={handleFooterLink}
        socials={[
          { id: "facebook", icon: "facebook", url: "https://facebook.com" },
          { id: "instagram", icon: "instagram", url: "https://instagram.com" },
          { id: "youtube", icon: "youtube", url: "https://youtube.com" },
        ]}
      />
    </div>
  );
}
