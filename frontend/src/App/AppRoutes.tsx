import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes, useLocation } from 'react-router-dom';

import ChunkErrorBoundary from 'Components/ChunkErrorBoundary';
import LoadingIndicator from 'Components/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import Overview from 'Overview/Overview';
import RequirePermission from 'Session/RequirePermission';
import { permissions } from 'Session/session';
import translate from 'Utilities/String/translate';

import NotFound from './NotFound';

/** A page is fetched when it is first opened: the first screen does not carry the code of the eleven others. */
const AccountKeys = lazy(() => import('Accounts/AccountKeys'));
const Accounts = lazy(() => import('Accounts/Accounts'));
const MyAccount = lazy(() => import('Accounts/MyAccount'));
const IdeaPage = lazy(() => import('Ideas/IdeaPage'));
const Incubator = lazy(() => import('Ideas/Incubator'));
const LinkMachine = lazy(() => import('Machines/LinkMachine'));
const Machines = lazy(() => import('Machines/Machines'));
const Courses = lazy(() => import('Notes/Courses'));
const Notes = lazy(() => import('Notes/Notes'));
const Settings = lazy(() => import('Settings/Settings'));
const Sources = lazy(() => import('Sources/Sources'));
const Status = lazy(() => import('System/Status/Status'));

/** While a page is fetched: the main landmark that the skip link points to is already there. */
function PageLoading() {
  return (
    <PageContent title={translate('Loading')}>
      <LoadingIndicator />
    </PageContent>
  );
}

export default function AppRoutes() {
  const { pathname } = useLocation();
  return (
    <ChunkErrorBoundary key={pathname}>
      <Suspense fallback={<PageLoading />}>
        <Routes>
          <Route element={<Overview />} path="/" />
          <Route element={<Navigate replace to="/system/status" />} path="/system" />
          <Route
            element={
              <RequirePermission permission={permissions.systemRead}>
                <Status />
              </RequirePermission>
            }
            path="/system/status"
          />
          <Route
            element={
              <RequirePermission permission={permissions.notesRead}>
                <Notes />
              </RequirePermission>
            }
            path="/notes"
          />
          <Route
            element={
              <RequirePermission permission={permissions.notesRead}>
                <Courses />
              </RequirePermission>
            }
            path="/courses"
          />
          <Route
            element={
              <RequirePermission permission={permissions.notesRead}>
                <Incubator />
              </RequirePermission>
            }
            path="/incubator"
          />
          <Route
            element={
              <RequirePermission permission={permissions.notesRead}>
                <IdeaPage />
              </RequirePermission>
            }
            path="/incubator/:slug"
          />
          <Route
            element={
              <RequirePermission permission={permissions.settingsManage}>
                <Settings />
              </RequirePermission>
            }
            path="/settings"
          />
          <Route
            element={
              <RequirePermission permission={permissions.sourcesManage}>
                <Sources />
              </RequirePermission>
            }
            path="/sources"
          />
          <Route
            element={
              <RequirePermission permission={permissions.conversationsRead}>
                <Machines />
              </RequirePermission>
            }
            path="/machines"
          />
          <Route
            element={
              <RequirePermission permission={permissions.collectorsManage}>
                <LinkMachine />
              </RequirePermission>
            }
            path="/link"
          />
          <Route element={<MyAccount />} path="/account" />
          <Route
            element={
              <RequirePermission permission={permissions.accountsManage}>
                <Accounts />
              </RequirePermission>
            }
            path="/accounts"
          />
          <Route
            element={
              <RequirePermission permission={permissions.accountsManage}>
                <AccountKeys />
              </RequirePermission>
            }
            path="/accounts/:id/keys"
          />
          <Route element={<NotFound />} path="*" />
        </Routes>
      </Suspense>
    </ChunkErrorBoundary>
  );
}
